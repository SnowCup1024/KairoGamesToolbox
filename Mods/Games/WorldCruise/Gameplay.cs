using main;
using form;
using game;
using HarmonyLib;
using kairo.unity.form;

namespace KairoMods;

internal sealed partial class Gameplay : Controls
{
    private static Option Boost(string name, int normal = 1, int max = 100) => new(name, $"正向效果可输入 1 至 {max} 倍", ControlKind.Factor, max) { NormalMax = normal };
    private readonly Option income = Boost("金钱收入", 2);
    private readonly Option walk = Boost("人物移动速度", 3, 5);
    private readonly Option exchange = Boost("交流点获得", 2);
    private readonly Option estimation = Boost("评价获得", 2);
    private readonly Option upkeep = new("维护免费", "免除船舶设施维护费用", ControlKind.Switch);
    private readonly Option keepMoney = new("金钱不减", "支出时保留余额，原交易条件仍需满足", ControlKind.Switch);
    private readonly Option setMoney = new("设置金钱", "输入新的金钱余额", ControlKind.Amount);
    private readonly Option road = new("道路免费", "免除铺设和拆除道路费用", ControlKind.Switch);
    private readonly Option gear = Boost("游戏速率", 1, 5);
    public override Group Normal { get; }
    public override Group[] Groups { get; }
    private readonly Harmony hooks;
    private readonly Action<string> warn;
    private static Gameplay? active;
    private static Gameplay? Live => active is { Ready: true } g ? g : null;
    private bool installed, failed, prepared;
    private IntPtr owner, form, save;
    private int slot = -1;
    private readonly HashSet<IntPtr> maps = [];
    private long nextMapsRefresh;
    private const long MoneyLimit = 999_999_999_999L;
    [ThreadStatic] private static int moneyDepth;

    public Gameplay(Harmony hooks, Action<string> warn)
    {
        this.hooks = hooks; this.warn = warn;
        Normal = new("", income, walk, exchange, estimation) { ShowZoom = true };
        Groups = [new("资金", income, keepMoney, setMoney), new("船舶经营", walk, exchange, estimation, road, upkeep), new("速率与缩放", gear) { ShowZoom = true }];
        SetCheats(false);
    }
    private void Bind(Type type, string name, string patch, bool after, Option[] affected, Type[] args, string? finalizer = null)
    {
        try {
            var original = AccessTools.Method(type, name, args) ?? throw new MissingMethodException(type.FullName, name);
            var method = new HarmonyMethod(typeof(Gameplay), patch);
            hooks.Patch(original, prefix: after ? null : method, postfix: after ? method : null,
                finalizer: finalizer == null ? null : new HarmonyMethod(typeof(Gameplay), finalizer));
        } catch (Exception ex) { foreach (var option in affected) option.Available = false; warn($"{type.Name}.{name} 无法启用：{ex}"); }
    }
    public static void Detach() => active = null;
    private static void Leave()
    {
        if (active is not { } g) return;
        g.Ready = false; g.Session++; g.Reset();
        (g.owner, g.form, g.save, g.slot) = (IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, -1);
        g.maps.Clear(); g.nextMapsRefresh = 0;
    }
    private bool Owns(AppData? a) => a != null && a.Pointer == owner && a.frmGame_?.Pointer == form && a.save_?.Pointer == save && AppData.currentSaveSlot_ == slot;
    private bool Owns(Human h, AppData a)
    {
        var map = h.map_;
        return Owns(a) && map != null && maps.Contains(map.Pointer);
    }
    private static long Money(AppData a) => a.save_.lngs[AppData.SAVEL_MONEY];
    public override void Prepare()
    {
        if (prepared || BaseScreen() == null) return;
        try {
            var values = AppData.GetInstance()?.sysSave_?.ints; int i = AppData.SYSSAVEI_OPEN_HIGHSPEED;
            if (values == null || i < 0 || i >= values.Length) return;
            if (values[i] == 0) values[i] = 1; prepared = true;
        } catch (Exception ex) { prepared = true; warn($"原生游戏速率选项不可用：{ex}"); }
    }
    public override void Refresh()
    {
        try {
            var a = BaseScreen() == nameof(GameForm) ? AppData.GetInstance() : null;
            var balances = a?.save_?.lngs; int i = AppData.SAVEL_MONEY;
            if (a?.frmGame_ == null || a.save_ == null || balances == null || i < 0 || i >= balances.Length) {
                if (Ready) Leave(); Status = "进入游轮经营画面后可用"; return;
            }
            if (!installed) { active = this; Install(); installed = true; }
            int current = AppData.currentSaveSlot_;
            if (owner != a.Pointer || form != a.frmGame_.Pointer || save != a.save_.Pointer || slot != current) {
                Reset(); Session++; maps.Clear(); nextMapsRefresh = 0; (owner, form, save, slot) = (a.Pointer, a.frmGame_.Pointer, a.save_.Pointer, current);
            }
            if (Environment.TickCount64 >= nextMapsRefresh)
            {
                maps.Clear();
                if (a.maps_ is { } currentMaps)
                    for (int n = 0; n < currentMaps.Length; n++)
                        if (currentMaps[n] is { } map) maps.Add(map.Pointer);
                nextMapsRefresh = Environment.TickCount64 + 1000;
            }
            Balance = Money(a); Limit = Math.Max(MoneyLimit, Balance); Status = $"金钱 {Balance:N0}"; Ready = true; failed = false;
        } catch (Exception ex) { if (Ready) Leave(); Status = "暂时无法读取游轮数据"; if (!failed) warn(ex.ToString()); failed = true; }
    }
    private void Install()
    {
        Option[] all = Items.ToArray();
        Bind(typeof(AppData), nameof(AppData.LoadGame), nameof(Leave), false, all, [typeof(int)]);
        Bind(typeof(AppData), nameof(AppData.LoadGame), nameof(Leave), false, all, [typeof(int), typeof(bool)]);
        Bind(typeof(AppData), nameof(AppData.NewGame), nameof(Leave), false, all, [typeof(int), typeof(string), typeof(int)]);
        Bind(typeof(TitleForm), nameof(TitleForm.Init), nameof(Leave), false, all, Type.EmptyTypes);
        Bind(typeof(AppData), nameof(AppData.AddMoney), nameof(AddMoney), false, [income, keepMoney], [typeof(int)], nameof(MoneyExit));
        Bind(typeof(AppData), nameof(AppData.SubMoney), nameof(SubMoney), false, [income, keepMoney], [typeof(int)], nameof(MoneyExit));
        Bind(typeof(AppData), nameof(AppData.GetTotalUpkeep), nameof(Upkeep), true, [upkeep], Type.EmptyTypes);
        Bind(typeof(Human), nameof(Human.AddExchangePoint), nameof(Exchange), false, [exchange], [typeof(int)]);
        Bind(typeof(Human), nameof(Human.AddEstimation), nameof(Estimation), false, [estimation], [typeof(int)]);
        Bind(typeof(Human), nameof(Human.GetMoveSpeed), nameof(Walk), true, [walk], Type.EmptyTypes);
        Bind(typeof(GameForm), nameof(GameForm.GetBuildRoadPrice), nameof(Road), true, [road], [typeof(int)]);
        Bind(typeof(GameForm), nameof(GameForm.GetDestructRoadPrice), nameof(Road), true, [road], [typeof(int)]);
        Bind(typeof(FormManagerBase), "GetTargetFps", nameof(FrameRate), true, [gear], Type.EmptyTypes);
    }
    private static void AddMoney(AppData __instance, ref int __0)
    {
        bool outer = moneyDepth++ == 0;
        if (!outer || Live is not { } g || !g.Owns(__instance)) return;
        if (__0 < 0 && g.keepMoney.Enabled) __0 = 0;
        else if (__0 > 0 && g.income.Enabled) {
            long current = Money(__instance); long room = MoneyLimit - current;
            if (current >= 0 && room > __0) __0 = (int)Math.Min(int.MaxValue, Math.Min(room, (long)__0 * g.income.Value));
        }
    }
    private static void SubMoney(AppData __instance, ref int __0) { bool outer = moneyDepth++ == 0; if (outer && __0 > 0 && Live is { } g && g.keepMoney.Enabled && g.Owns(__instance)) __0 = 0; }
    private static void MoneyExit() => moneyDepth = Math.Max(0, moneyDepth - 1);
    private static int Scale(int value, Option option) => value > 0 && option.Enabled
        ? (int)Math.Min(int.MaxValue, (long)value * option.Value) : value;
    private static void Exchange(Human __instance, ref int __0)
    {
        if (Live is { } g && AppData.GetInstance() is { } a && g.Owns(__instance, a)) __0 = Scale(__0, g.exchange);
    }
    private static void Estimation(Human __instance, ref int __0)
    {
        if (Live is { } g && AppData.GetInstance() is { } a && g.Owns(__instance, a)) __0 = Scale(__0, g.estimation);
    }
    private static void Upkeep(AppData __instance, ref int __result)
    {
        if (__result > 0 && Live is { } g && g.upkeep.Enabled && g.Owns(__instance)) __result = 0;
    }
    private static void Walk(Human __instance, ref float __result) { if (__result > 0 && Live is { } g && g.walk.Enabled && AppData.GetInstance() is { } a && g.Owns(__instance, a)) __result *= g.walk.Value; }
    private static void Road(GameForm __instance, ref int __result) { if (__result > 0 && Live is { } g && g.road.Enabled && __instance.Pointer == g.form && g.Owns(AppData.GetInstance())) __result = 0; }
    public override long Current(Option option) => option == setMoney && Ready && AppData.GetInstance() is { } a && Owns(a) ? Money(a) : 0;
    public override long Maximum(Option option) => Math.Max(MoneyLimit, Current(option));
    public override string Preview(Option action) => "";
    public override string Execute(Option action, long? amount)
    {
        if (!Cheats || !Ready || action != setMoney || !action.Available || BaseScreen() != nameof(GameForm) || AppData.GetInstance() is not { } a || !Owns(a)) return "当前游轮会话不可用";
        if (amount is not long value || value < 0 || value > Maximum(action)) return "数值超出可输入范围";
        a.save_.lngs[AppData.SAVEL_MONEY] = value; Balance = value; return $"当前金钱   {value:N0}";
    }
}

