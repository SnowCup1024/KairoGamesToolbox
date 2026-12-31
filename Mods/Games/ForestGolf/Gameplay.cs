using data;
using form;
using game;
using HarmonyLib;
using kairo.unity.form;
using main;
using static KairoMods.ControlKind;

namespace KairoMods;

internal sealed partial class Gameplay : Controls
{
    private static Option Boost(string name, int normal = 1, int max = 100) =>
        new(name, $"放大正向增量，可输入 1 至 {max} 倍", Factor, max) { NormalMax = normal };
    private static Option Toggle(string name, string hint) => new(name, hint, Switch);

    private readonly Option income = Boost("球场收入", 2);
    private readonly Option courseFee = Boost("游客打球费", 1, 10);
    private readonly Option shotDistance = Boost("击球距离", 2, 5);
    private readonly Option gear = Boost("游戏速率", 1, 5);

    private readonly Option keepMoney = Toggle("金钱不减", "支付时保留余额，仍遵守游戏原有条件");
    private readonly Option setMoney = new("设置金钱", "输入新的金钱余额", Amount);
    private readonly Option freeBuild = Toggle("免费建造", "球场、道路及设施建造免金钱费用");
    private readonly Option freeItems = Toggle("免费购买道具", "道具购买免金钱费用，保留其他购买条件");
    private readonly Option freeRounds = Toggle("免费打球", "游客打球免除球场费用");

    public override Group Normal { get; }
    public override Group[] Groups { get; }

    private static Gameplay? active;
    private static Gameplay? Live => active is { Ready: true } game ? game : null;
    private readonly Harmony hooks;
    private readonly Action<string> warn;
    private bool installed, failed;
    private IntPtr owner, form, save;
    private int slot = -1;

    [ThreadStatic] private static int buildDepth;
    private const long BalanceLimit = 999_999_999_999L;

    public Gameplay(Harmony hooks, Action<string> warn)
    {
        this.hooks = hooks;
        this.warn = warn;
        Normal = new("", income, shotDistance) { ShowZoom = true };
        Groups =
        [
            new("资金与经营", keepMoney, income, setMoney, courseFee),
            new("球场与设施", freeBuild, freeItems, freeRounds),
            new("比赛与击球", shotDistance),
            new("速率与缩放", gear) { ShowZoom = true }
        ];
        SetCheats(false);
    }

    private void Bind(Type type, string method, string patch, bool after, Option[] affected,
        Type[]? arguments = null)
    {
        try
        {
            var original = AccessTools.Method(type, method, arguments) ??
                throw new MissingMethodException(type.FullName, method);
            var handler = new HarmonyMethod(typeof(Gameplay), patch);
            hooks.Patch(original, prefix: after ? null : handler, postfix: after ? handler : null);
        }
        catch (Exception ex)
        {
            foreach (var option in affected) option.Available = false;
            warn($"{type.Name}.{method} 无法启用：{ex}");
        }
    }

    private void Scope(Type type, string method, string before, string after, Option option,
        Type[] arguments)
    {
        try
        {
            var original = AccessTools.Method(type, method, arguments) ??
                throw new MissingMethodException(type.FullName, method);
            hooks.Patch(original,
                prefix: new HarmonyMethod(typeof(Gameplay), before),
                finalizer: new HarmonyMethod(typeof(Gameplay), after));
        }
        catch (Exception ex)
        {
            option.Available = false;
            warn($"{type.Name}.{method} 无法启用：{ex}");
        }
    }

    public override void Refresh()
    {
        try
        {
            var app = BaseScreen() == nameof(GameForm) ? AppData.GetInstance() : null;
            var balances = app?.save_?.lngs;
            int index = AppData.SAVEL_MONEY;
            if (app?.frmGame_ == null || app.map_ == null || app.save_ == null || balances == null ||
                index < 0 || index >= balances.Length)
            {
                if (Ready) Leave();
                Status = "进入高尔夫球场经营画面后可用";
                return;
            }

            if (!installed)
            {
                active = this;
                Install();
                installed = true;
            }
            int currentSlot = AppData.currentSaveSlot_;
            if (owner != app.Pointer || form != app.frmGame_.Pointer || save != app.save_.Pointer || slot != currentSlot)
            {
                Reset();
                Session++;
                (owner, form, save, slot) = (app.Pointer, app.frmGame_.Pointer, app.save_.Pointer, currentSlot);
            }

            Balance = balances[index];
            Limit = BalanceLimit;
            Status = $"金钱 {Balance:N0}  ·  高尔夫经营中";
            Ready = true;
            failed = false;
        }
        catch (Exception ex)
        {
            if (Ready) Leave();
            Status = "暂时无法读取高尔夫经营数据";
            if (!failed) warn(ex.ToString());
            failed = true;
        }
    }

    private bool Owns(AppData? app) => app != null && app.Pointer == owner &&
        app.frmGame_?.Pointer == form && app.save_?.Pointer == save && AppData.currentSaveSlot_ == slot;

    private bool Owns(GameForm? screen) => screen != null && screen.Pointer == form &&
        AppData.GetInstance() is { } app && Owns(app);

    public static void Detach() => active = null;

    private static void Leave()
    {
        if (active is not { } game) return;
        game.Ready = false;
        game.Session++;
        game.Reset();
        game.owner = IntPtr.Zero;
        game.form = IntPtr.Zero;
        game.save = IntPtr.Zero;
        game.slot = -1;
    }

    private void Install()
    {
        // The game owns save transitions through AppData.LoadGame/NewGame.
        Bind(typeof(AppData), nameof(AppData.LoadGame), nameof(Leave), false, [],
            [typeof(int), typeof(bool)]);
        Bind(typeof(AppData), nameof(AppData.NewGame), nameof(Leave), false, [],
            [typeof(int), typeof(string), typeof(bool), typeof(int)]);
        Bind(typeof(TitleForm), nameof(TitleForm.Init), nameof(Leave), false, [], Type.EmptyTypes);

        Bind(typeof(AppData), nameof(AppData.Add_money), nameof(AddMoney), false, [income],
            [typeof(long), typeof(int)]);
        Bind(typeof(AppData), nameof(AppData.Sub_money), nameof(SubMoney), false, [keepMoney],
            [typeof(int), typeof(int)]);
        Bind(typeof(AppData), nameof(AppData.ChPayMoney), nameof(PayBuild), false, [freeBuild],
            [typeof(int)]);
        Scope(typeof(GameForm), nameof(GameForm.Ch_build), nameof(BeginBuild), nameof(EndBuild), freeBuild,
            [typeof(int), typeof(int), typeof(int), typeof(bool)]);
        Scope(typeof(GameForm), nameof(GameForm.Ch_buildAll), nameof(BeginBuild), nameof(EndBuild), freeBuild,
            [typeof(int), typeof(int), typeof(int), typeof(TenantData), typeof(bool)]);

        Bind(typeof(ItemData), nameof(ItemData.Get_price), nameof(ItemPrice), true, [freeItems],
            [typeof(bool), typeof(int)]);
        Bind(typeof(Character2), nameof(Character2.Get_playCoursePrice), nameof(PlayPrice), true, [courseFee, freeRounds],
            [typeof(Course)]);
        Bind(typeof(Character2), nameof(Character2.Get_shotMaxDis_yard), nameof(ShotDistance), true,
            [shotDistance], Type.EmptyTypes);
        Bind(typeof(FormManagerBase), "GetTargetFps", nameof(FrameRate), true, [gear], Type.EmptyTypes);
    }

    private static void BeginBuild(GameForm __instance, out bool __state)
    {
        __state = Live is { } game && game.freeBuild.Enabled && game.Owns(__instance);
        if (__state) buildDepth++;
    }

    private static void EndBuild(bool __state)
    {
        if (__state) buildDepth = Math.Max(0, buildDepth - 1);
    }
}
