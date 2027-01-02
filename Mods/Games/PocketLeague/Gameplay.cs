using form;
using game;
using main;
using HarmonyLib;
using kairo.unity.form;

namespace KairoMods;
internal sealed partial class Gameplay : Controls
{
    private static Option Boost(string label, int normal = 1) => new(label, "可输入 1 至 100 倍", ControlKind.Factor, 100) { NormalMax = normal };
    private static Option Toggle(string label, string hint) => new(label, hint, ControlKind.Switch);
    private readonly Option income = Boost("资金收入", 2), research = Boost("研究点获得", 2), training = Boost("教练训练经验", 2), gear = new("游戏速率", "可输入 1 至 5 倍", ControlKind.Factor, 5);
    private readonly Option aura = Boost("球员气场积累", 2);
    private readonly Option keepMoney = Toggle("资金不减", "支出时保留余额，原有支付条件仍生效"), keepResearch = Toggle("研究点不减", "消费时保留研究点");
    private readonly Option setMoney = new("设置资金", "输入新的资金余额", ControlKind.Amount);
    private const long MoneyLimit = 999_999_999_999L;
    private readonly Harmony hooks;
    private readonly Action<string> warn;
    private static Gameplay? active;
    private static Gameplay? Live => active is { Ready: true } g ? g : null;
    private bool installed, prepared, failed;
    private IntPtr owner, form, save, user;
    private int slot = -1;
    [ThreadStatic] private static int moneyDepth, researchDepth;
    public override Group Normal { get; }
    public override Group[] Groups { get; }
    public Gameplay(Harmony hooks, Action<string> warn)
    {
        this.hooks = hooks; this.warn = warn;
        Normal = new("", income, research, training, aura) { ShowZoom = true };
        Groups = [new("俱乐部经营", income, keepMoney, setMoney, research, keepResearch), new("训练与比赛", training, aura), new("速率与缩放", gear) { ShowZoom = true }];
        SetCheats(false);
    }
    private void Bind(Type type, string method, string patch, bool after, Option[] affected, Type[] args, string? finalizer = null)
    {
        try {
            var target = AccessTools.Method(type, method, args) ?? throw new MissingMethodException(type.FullName, method);
            var handler = new HarmonyMethod(typeof(Gameplay), patch);
            hooks.Patch(target, prefix: after ? null : handler, postfix: after ? handler : null, finalizer: finalizer == null ? null : new HarmonyMethod(typeof(Gameplay), finalizer));
        } catch (Exception ex) { foreach (var option in affected) option.Available = false; warn($"{type.Name}.{method} 无法启用：{ex}"); }
    }
    public override void Prepare()
    {
        if (prepared || BaseScreen() == null) return;
        try {
            var values = AppData.GetInstance()?.sysSave_?.ints; int index = AppData.SYSSAVEI_OPEN_HIGHSPEED;
            if (values == null || index < 0 || index >= values.Length) return;
            if (values[index] == 0) values[index] = 1;
            prepared = true;
        } catch (Exception ex) { prepared = true; warn($"原生高速选项不可用：{ex}"); }
    }
    public override void Refresh()
    {
        try {
            var app = BaseScreen() == nameof(GameForm) ? AppData.GetInstance() : null;
            var u = AppData.udat_; var balances = app?.save_?.lngs; int index = AppData.SAVEL_MONEY;
            if (app?.frmGame_ == null || app.save_ == null || u == null || app.frmGame_.udat_?.Pointer != u.Pointer || balances == null || index < 0 || index >= balances.Length) {
                if (Ready) Leave(); Status = "进入俱乐部经营画面后可用"; return;
            }
            if (!installed) { active = this; Install(); installed = true; }
            int now = AppData.currentSaveSlot_;
            if (owner != app.Pointer || form != app.frmGame_.Pointer || save != app.save_.Pointer || user != u.Pointer || slot != now) {
                Reset(); Session++; (owner, form, save, user, slot) = (app.Pointer, app.frmGame_.Pointer, app.save_.Pointer, u.Pointer, now);
            }
            Balance = balances[index]; Limit = Math.Max(Balance, MoneyLimit); Status = $"资金 {Balance:N0}"; Ready = true; failed = false;
        } catch (Exception ex) { if (Ready) Leave(); Status = "暂时无法读取俱乐部数据"; if (!failed) warn(ex.ToString()); failed = true; }
    }
    public static void Detach() => active = null;
    private static void Leave() { if (active is not { } g) return; g.Ready = false; g.Session++; g.Reset(); (g.owner,g.form,g.save,g.user,g.slot) = (IntPtr.Zero,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero,-1); }
    private bool Owns(AppData? app) => app != null && app.Pointer == owner && app.frmGame_?.Pointer == form && app.save_?.Pointer == save && AppData.udat_?.Pointer == user && app.frmGame_?.udat_?.Pointer == user && AppData.currentSaveSlot_ == slot;
    private bool Owns(UserData? data) => data != null && data.Pointer == user && Owns(AppData.GetInstance());
    public override long Current(Option option) => Ready && AppData.GetInstance() is { } app && Owns(app) ? app.save_.lngs[AppData.SAVEL_MONEY] : 0;
    public override long Maximum(Option option) => Math.Max(MoneyLimit, Current(option));
    public override string Preview(Option action) => "";
    public override string Execute(Option action, long? amount)
    {
        if (!Cheats || !Ready || !action.Available || action != setMoney || BaseScreen() != nameof(GameForm) || AppData.GetInstance() is not { } app || !Owns(app)) return "当前俱乐部会话不可用";
        if (amount is not long value || value < 0 || value > Maximum(action)) return "数值超出可输入范围";
        app.save_.lngs[AppData.SAVEL_MONEY] = value; Balance = value; return $"当前资金 {value:N0}";
    }
    private void Install()
    {
        var all = Items.ToArray();
        Bind(typeof(AppData), nameof(AppData.LoadGame), nameof(Leave), false, all, [typeof(int)]);
        Bind(typeof(AppData), nameof(AppData.LoadGame), nameof(Leave), false, all, [typeof(int),typeof(bool)]);
        Bind(typeof(AppData), nameof(AppData.NewGame), nameof(Leave), false, all, [typeof(int),typeof(string)]);
        Bind(typeof(TitleForm), nameof(TitleForm.Init), nameof(Leave), false, all, []);
        Bind(typeof(AppData), nameof(AppData.AddMoney), nameof(AddMoney), false, [income,keepMoney], [typeof(int),typeof(int)], nameof(MoneyExit));
        Bind(typeof(AppData), nameof(AppData.SubMoney), nameof(SubMoney), false, [income,keepMoney], [typeof(int),typeof(int)], nameof(MoneyExit));
        Bind(typeof(UserData), nameof(UserData.AddResearchPoint), nameof(AddResearch), false, [research,keepResearch], [typeof(int),typeof(int)], nameof(ResearchExit));
        Bind(typeof(UserData), nameof(UserData.SubResearchPoint), nameof(SubResearch), false, [research,keepResearch], [typeof(int),typeof(int)], nameof(ResearchExit));
        Bind(typeof(data.SupervisorData), nameof(data.SupervisorData.GetTrainigGetExp), nameof(Training), true, [training], []);
        Bind(typeof(data.PlayerData), nameof(data.PlayerData.AddAuraPoint), nameof(Aura), false,
            [aura], [typeof(int), typeof(bool)]);
        Bind(typeof(FormManagerBase), "GetTargetFps", nameof(FrameRate), true, [gear], []);
    }
    private static void Training(data.SupervisorData __instance, ref int __result)
    {
        if (__result <= 0 || Live is not { } g || !g.training.Enabled ||
            AppData.GetInstance() is not { } app || !g.Owns(app) || AppData.udat_ is not { } u)
            return;

        var supervisors = app.svisorData_;
        int index = u.selectSupervisorId_;
        if (supervisors == null || index < 0 || index >= supervisors.Length ||
            supervisors[index]?.Pointer != __instance.Pointer)
            return;

        __result = Scale(__result, g.training.Value);
    }

    private static void Aura(data.PlayerData __instance, ref int __0)
    {
        if (__0 <= 0 || Live is not { } g || !g.aura.Enabled ||
            AppData.udat_ is not { } u || !g.Owns(u) || u.memberPDataist_ is not { } members)
            return;

        // The roster is an untyped Vector. Only apply the bonus to the very same player object.
        if (members.Contains(__instance))
            __0 = Scale(__0, g.aura.Value);
    }

    private static int Scale(int value, int factor) =>
        (int)Math.Max(value, Math.Min((long)value * factor, int.MaxValue / 2));
    private static void AddMoney(AppData __instance, ref int __0)
    {
        if (moneyDepth++ == 0 && Live is { } g && g.Owns(__instance) && __0 > 0 && g.income.Enabled)
            __0 = Scale(__0, g.income.Value);
    }

    private static void SubMoney(AppData __instance, ref int __0)
    {
        if (moneyDepth++ == 0 && Live is { } g && g.Owns(__instance) && __0 > 0 && g.keepMoney.Enabled)
            __0 = 0;
    }

    private static Exception? MoneyExit(Exception? __exception)
    {
        if (moneyDepth > 0) moneyDepth--;
        return __exception;
    }

    private static void AddResearch(UserData __instance, ref int __1)
    {
        if (researchDepth++ == 0 && Live is { } g && g.Owns(__instance) && __1 > 0 && g.research.Enabled)
            __1 = Scale(__1, g.research.Value);
    }

    private static void SubResearch(UserData __instance, ref int __1)
    {
        if (researchDepth++ == 0 && Live is { } g && g.Owns(__instance) && __1 > 0 && g.keepResearch.Enabled)
            __1 = 0;
    }

    private static Exception? ResearchExit(Exception? __exception)
    {
        if (researchDepth > 0) researchDepth--;
        return __exception;
    }
}
