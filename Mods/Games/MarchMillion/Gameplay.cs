using form;
using HarmonyLib;
using kairo.unity.form;
using main;
using static KairoMods.ControlKind;

namespace KairoMods;

internal sealed partial class Gameplay : Controls
{
    private readonly Option income = new("资金获得倍率", "只放大结算时的资金增量", Factor, 100) { NormalMax = 2 };
    private readonly Option tickets = new("票券获得倍率", "只放大正向票券获得", Factor, 100) { NormalMax = 2 };
    private readonly Option keepMoney = new("金钱不减", "扣款时保留余额，仍须满足游戏原有支付条件", Switch);
    private readonly Option keepTickets = new("票券不减", "消费票券时保留余额", Switch);
    private readonly Option setMoney = new("设置金钱", "输入新的资金余额", Amount);
    private readonly Option setTickets = new("设置票券", "输入新的票券数量", Amount);
    private readonly Option gear = new("游戏速率", "调整游戏帧率，可输入 1 至 5 倍", Factor, 5);
    public override Group Normal { get; }
    public override Group[] Groups { get; }
    private static Gameplay? active;
    private static Gameplay? Live => active is { Ready: true } g ? g : null;
    private readonly Harmony hooks;
    private readonly Action<string> warn;
    private bool installed, failed, prepared;
    private IntPtr owner, form, save;
    private int slot = -1;
    private const int MoneyLimit = 999_999_999;
    [ThreadStatic] private static int moneyDepth;
    private readonly record struct MoneyState(bool Valid, int Before, int Session);
    private const int TicketLimit = 999_999_999;

    public Gameplay(Harmony hooks, Action<string> warn)
    {
        this.hooks = hooks; this.warn = warn;
        Normal = new("", income, tickets) { ShowZoom = true };
        Groups = [new("资金与票券", keepMoney, income, setMoney, tickets, keepTickets, setTickets), new("速率与缩放", gear) { ShowZoom = true }];
        SetCheats(false);
    }
    public override void Prepare()
    {
        if (prepared || BaseScreen() == null) return;
        try
        {
            var values = AppData.GetInstance()?.sysSave_?.ints;
            int index = AppData.SYSSAVEI_OPEN_HIGHSPEED;
            if (values == null || index < 0 || index >= values.Length) return;
            if (values[index] == 0) values[index] = 1;
            prepared = true;
        }
        catch (Exception ex) { prepared = true; warn($"原生游戏速率选项不可用：{ex}"); }
    }
    public override void Refresh()
    {
        try
        {
            var app = BaseScreen() == nameof(GameForm) ? AppData.GetInstance() : null;
            var money = app?.save_?.lngs;
            var values = app?.save_?.ints;
            if (app?.frmGame_ == null || money == null || values == null || AppData.SAVEL_MONEY < 0 ||
                AppData.SAVEL_MONEY >= money.Length || AppData.SAVEI_TICKET < 0 || AppData.SAVEI_TICKET >= values.Length)
            { if (Ready) Leave(); Status = "进入经营画面后可用"; return; }
            if (!installed) { active = this; Install(); installed = true; }
            int current = AppData.currentSaveSlot_;
            if (owner != app.Pointer || form != app.frmGame_.Pointer || save != app.save_.Pointer || slot != current)
            { Reset(); Session++; (owner, form, save, slot) = (app.Pointer, app.frmGame_.Pointer, app.save_.Pointer, current); }
            Balance = MyFormBase.Shikin; Limit = Math.Max(MoneyLimit, Balance);
            Status = $"资金 {Balance:N0}";
            Ready = true; failed = false;
        }
        catch (Exception ex) { if (Ready) Leave(); Status = "暂时无法读取经营数据"; if (!failed) warn(ex.ToString()); failed = true; }
    }
    public static void Detach() => active = null;
    private static void Leave()
    {
        if (active is not { } g) return;
        g.Ready = false; g.Session++; g.Reset();
        (g.owner, g.form, g.save, g.slot) = (IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, -1);
    }
    private bool Owns(AppData? app) => app != null && app.Pointer == owner && app.frmGame_?.Pointer == form &&
        app.save_?.Pointer == save && AppData.currentSaveSlot_ == slot;
    private void Bind(Type type, string method, string patch, bool after, Option[] affected, Type[] args, string? postfix = null, string? finalizer = null)
    {
        try
        {
            var target = AccessTools.Method(type, method, args) ?? throw new MissingMethodException(type.FullName, method);
            var handler = new HarmonyMethod(typeof(Gameplay), patch);
            hooks.Patch(target, prefix: after ? null : handler, postfix: after ? handler : postfix == null ? null : new HarmonyMethod(typeof(Gameplay), postfix),
                finalizer: finalizer == null ? null : new HarmonyMethod(typeof(Gameplay), finalizer));
        }
        catch (Exception ex) { foreach (var item in affected) item.Available = false; warn($"{type.Name}.{method} 无法启用：{ex}"); }
    }
    private void Install()
    {
        Option[] all = Items.ToArray();
        Bind(typeof(AppData), nameof(AppData.LoadGame), nameof(Leave), false, all, [typeof(int)]);
        Bind(typeof(AppData), nameof(AppData.LoadGame), nameof(Leave), false, all, [typeof(int), typeof(bool)]);
        Bind(typeof(AppData), nameof(AppData.NewGame), nameof(Leave), false, all, [typeof(string)]);
        Bind(typeof(TitleForm), nameof(TitleForm.Init), nameof(Leave), false, all, Type.EmptyTypes);
        Bind(typeof(MyFormBase), nameof(MyFormBase.Calcu), nameof(MoneyBefore), false, [income, keepMoney], [typeof(long), typeof(int)], nameof(MoneyAfter), nameof(MoneyExit));
        Bind(typeof(AppData), nameof(AppData.AddTicket), nameof(AddTicket), false, [tickets], [typeof(int)]);
        Bind(typeof(AppData), nameof(AppData.SubTicket), nameof(SubTicket), false, [keepTickets], [typeof(int)]);
        Bind(typeof(FormManagerBase), "GetTargetFps", nameof(FrameRate), true, [gear], Type.EmptyTypes);
    }
    private static void MoneyBefore(out MoneyState __state)
    {
        bool outer = moneyDepth++ == 0;
        var g = Live;
        __state = outer && g != null && g.Owns(AppData.GetInstance())
            ? new(true, MyFormBase.Shikin, g.Session) : default;
    }
    private static void MoneyAfter(MoneyState __state)
    {
        if (!__state.Valid || Live is not { } g || g.Session != __state.Session || !g.Owns(AppData.GetInstance())) return;
        int current = MyFormBase.Shikin;
        long delta = (long)current - __state.Before;
        if (delta < 0 && g.keepMoney.Enabled) MyFormBase.Shikin = __state.Before;
        else if (delta > 0 && g.income.Enabled && current < MoneyLimit)
            MyFormBase.Shikin = (int)Math.Min(MoneyLimit, current + delta * (g.income.Value - 1L));
    }
    private static void MoneyExit() => moneyDepth = Math.Max(0, moneyDepth - 1);
    private static void AddTicket(AppData __instance, ref int __0)
    {
        if (__0 <= 0 || Live is not { } g || !g.tickets.Enabled || !g.Owns(__instance)) return;
        var values = __instance.save_.ints; int index = AppData.SAVEI_TICKET;
        if (values == null || index < 0 || index >= values.Length) return;
        long room = Math.Max(0, TicketLimit - (long)values[index]);
        if (room >= __0) __0 = (int)Math.Min(room, (long)__0 * g.tickets.Value);
    }
    private static void SubTicket(AppData __instance, ref int __0)
    { if (__0 > 0 && Live is { } g && g.keepTickets.Enabled && g.Owns(__instance)) __0 = 0; }
    public override long Current(Option option)
    {
        if (!Ready || AppData.GetInstance() is not { } app || !Owns(app)) return 0;
        return option == setMoney ? MyFormBase.Shikin : option == setTickets ? app.save_.ints[AppData.SAVEI_TICKET] : 0;
    }
    public override long Maximum(Option option) => option == setMoney ? Math.Max(MoneyLimit, Current(option)) : Math.Max(TicketLimit, Current(option));
    public override string Preview(Option action) => "";
    public override string Execute(Option action, long? amount)
    {
        if (!Cheats || !Ready || !action.Available || BaseScreen() != nameof(GameForm) || AppData.GetInstance() is not { } app || !Owns(app)) return "当前经营会话不可用";
        if (action != setMoney && action != setTickets) return "当前操作不可用";
        if (amount is not long value || value < 0 || value > Maximum(action)) return "数值超出可输入范围";
        if (action == setMoney) { if (value > int.MaxValue) return "数值超出可输入范围"; MyFormBase.Shikin = (int)value; Balance = value; }
        else { if (value > int.MaxValue) return "数值超出可输入范围"; app.save_.ints[AppData.SAVEI_TICKET] = (int)value; }
        return $"当前{action.Label[2..]}   {value:N0}";
    }
}
