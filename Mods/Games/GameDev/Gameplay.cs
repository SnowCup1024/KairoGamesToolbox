using form;
using HarmonyLib;
using kairo.unity.form;
using main;
using static KairoMods.ControlKind;

namespace KairoMods;

internal sealed partial class Gameplay : Controls
{
    private static Option Boost(string label, int normal = 1, int max = 100) =>
        new(label, $"正向变化倍率，可输入 1 至 {max} 倍", Factor, max) { NormalMax = normal };
    private readonly Option income = Boost("资金获得倍率", 2);
    private readonly Option promotion = Boost("宣传人气增量", 2, 20);
    private readonly Option keepMoney = new("金钱不减", "结算支出后保留资金，原有支付条件仍生效", Switch);
    private readonly Option setMoney = new("设置金钱", "输入新的公司资金", Amount);
    private readonly Option gear = Boost("游戏速率", 1, 5);
    public override Group Normal { get; }
    public override Group[] Groups { get; }
    private static Gameplay? active;
    private static Gameplay? Live => active is { Ready: true } g ? g : null;
    private readonly Harmony hooks;
    private readonly Action<string> warn;
    private bool installed, failed;
    private IntPtr owner, form, save;
    private int slot = -1;
    private const int BalanceLimit = 999_999_999;
    [ThreadStatic] private static int moneyDepth;
    [ThreadStatic] private static int popularityDepth;

    public Gameplay(Harmony hooks, Action<string> warn)
    {
        this.hooks = hooks; this.warn = warn;
        Normal = new("", income, promotion) { ShowZoom = true };
        Groups = [new("公司资金", keepMoney, income, setMoney),
            new("游戏销售", promotion), new("速率与缩放", gear) { ShowZoom = true }];
        SetCheats(false);
    }

    private void Bind(Type type, string method, string patch, bool after, Option[] affected, Type[] args, string? finalizer = null, string? postfix = null)
    {
        try
        {
            var target = AccessTools.Method(type, method, args) ?? throw new MissingMethodException(type.FullName, method);
            var handler = new HarmonyMethod(typeof(Gameplay), patch);
            hooks.Patch(target, prefix: after ? null : handler,
                postfix: after ? handler : postfix == null ? null : new HarmonyMethod(typeof(Gameplay), postfix),
                finalizer: finalizer == null ? null : new HarmonyMethod(typeof(Gameplay), finalizer));
        }
        catch (Exception ex)
        {
            foreach (var option in affected) option.Available = false;
            warn($"{type.Name}.{method} 无法启用：{ex}");
        }
    }

    public override void Refresh()
    {
        try
        {
            if (BaseScreen() != nameof(GameForm)) { if (Ready) Leave(); Status = "进入公司经营画面后可用"; return; }
            var app = AppData.GetInstance();
            if (app?.frmGame_ == null || app.save_ == null) { if (Ready) Leave(); Status = "进入公司经营画面后可用"; return; }
            if (!installed) { active = this; Install(); installed = true; }
            int currentSlot = AppData.currentSaveSlot_;
            if (owner != app.Pointer || form != app.frmGame_.Pointer || save != app.save_.Pointer || slot != currentSlot)
            {
                Reset(); Session++;
                (owner, form, save, slot) = (app.Pointer, app.frmGame_.Pointer, app.save_.Pointer, currentSlot);
            }
            Balance = GameForm.Shikin;
            Limit = Math.Max(BalanceLimit, Balance);
            Status = $"资金 {Balance:N0}";
            Ready = true; failed = false;
        }
        catch (Exception ex)
        {
            if (Ready) Leave(); Status = "暂时无法读取公司经营数据";
            if (!failed) warn(ex.ToString()); failed = true;
        }
    }
    public static void Detach() => active = null;
    private static void Leave()
    {
        if (active is not { } g) return;
        g.Ready = false; g.Session++; g.Reset();
        (g.owner, g.form, g.save, g.slot) = (IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, -1);
    }
    private bool Owns(GameForm? game) => game != null && game.Pointer == form && AppData.GetInstance() is { } app &&
        app.Pointer == owner && app.frmGame_?.Pointer == form && app.save_?.Pointer == save && AppData.currentSaveSlot_ == slot;

    private void Install()
    {
        Bind(typeof(AppData), nameof(AppData.LoadGame), nameof(Leave), false, Items.ToArray(), [typeof(int)]);
        Bind(typeof(AppData), nameof(AppData.LoadGame), nameof(Leave), false, Items.ToArray(), [typeof(int), typeof(bool)]);
        Bind(typeof(AppData), nameof(AppData.NewGame), nameof(Leave), false, Items.ToArray(), [typeof(int), typeof(string)]);
        Bind(typeof(TitleForm), nameof(TitleForm.Init), nameof(Leave), false, Items.ToArray(), Type.EmptyTypes);
        Bind(typeof(GameForm), nameof(GameForm.Calcu), nameof(MoneyBefore), false, [income, keepMoney], [typeof(long), typeof(int)], nameof(MoneyExit), nameof(MoneyAfter));
        Bind(typeof(GameForm), nameof(GameForm.AddHanbaiSendenNinki), nameof(Popularity), false, [promotion], [typeof(int), typeof(int)], nameof(PopularityExit));
        Bind(typeof(GameForm), nameof(GameForm.AddHanbaiSyokaiNinki), nameof(Popularity), false, [promotion], [typeof(int), typeof(int)], nameof(PopularityExit));
        Bind(typeof(FormManagerBase), "GetTargetFps", nameof(FrameRate), true, [gear], Type.EmptyTypes);
    }
    public override long Current(Option option) => Ready && AppData.GetInstance()?.frmGame_ is { } game && Owns(game) ? GameForm.Shikin : 0;
    public override long Maximum(Option option) => Math.Max(BalanceLimit, Current(option));
    public override string Preview(Option action) => "";
    public override string Execute(Option action, long? amount)
    {
        if (!Cheats || !Ready || action != setMoney || !action.Available || BaseScreen() != nameof(GameForm) ||
            AppData.GetInstance()?.frmGame_ is not { } game || !Owns(game)) return "当前公司会话不可用";
        if (amount is not long value || value < 0 || value > Maximum(action) || value > int.MaxValue) return "数值超出可输入范围";
        GameForm.Shikin = (int)value; Balance = value;
        return $"当前资金   {value:N0}";
    }
}
