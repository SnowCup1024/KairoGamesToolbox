using form;
using game;
using HarmonyLib;
using main;

namespace KairoMods;
internal sealed partial class Gameplay : Controls
{
    private static Option Boost(string name, int normal = 1, int max = 100) => new(name, $"正向效果可输入 1 至 {max} 倍", ControlKind.Factor, max) { NormalMax = normal };
    private static Option Toggle(string name, string hint) => new(name, hint, ControlKind.Switch);
    private readonly Option income = Boost("金钱收入", 2), research = Boost("研究点获得", 2), walk = Boost("游客移动速度", 3, 5), exp = Boost("游客经验", 2, 20);
    private readonly Option keepMoney = Toggle("金钱不减", "支出时保留余额，原交易条件仍需满足"), keepResearch = Toggle("研究点不减", "消费时保留研究点"), stamina = Toggle("游客体力不减", "游客消耗体力时保留当前体力"), road = Toggle("道路免费", "免除铺设道路的费用");
    private readonly Option setMoney = new("设置金钱", "输入新的金钱余额", ControlKind.Amount), setResearch = new("设置研究点", "输入新的研究点余额", ControlKind.Amount);
    private readonly Option gear = Boost("游戏速率", 1, 5);
    public override Group Normal { get; }
    public override Group[] Groups { get; }
    private readonly Harmony hooks;
    private readonly Action<string> warn;
    private static Gameplay? active;
    private static Gameplay? Live => active is { Ready: true } g ? g : null;
    private bool installed, failed, prepared, editing;
    private IntPtr owner, form, save, player, map;
    private int slot = -1;
    private const long MoneyLimit = 999_999_999_999L;
    [ThreadStatic] private static int researchDepth;
    public Gameplay(Harmony hooks, Action<string> warn)
    {
        this.hooks = hooks; this.warn = warn;
        Normal = new("", income, research, walk, exp) { ShowZoom = true };
        Groups = [new("资金与研究", income, keepMoney, setMoney, research, keepResearch, setResearch), new("游客与设施", walk, exp, stamina, road), new("速率与缩放", gear) { ShowZoom = true }];
        SetCheats(false);
    }
    private void Bind(Type type, string method, string patch, bool after, Option[] affected, Type[] args, string? finalizer = null)
    {
        try { var target = AccessTools.Method(type, method, args) ?? throw new MissingMethodException(type.FullName, method); var handler = new HarmonyMethod(typeof(Gameplay), patch); hooks.Patch(target, prefix: after ? null : handler, postfix: after ? handler : null, finalizer: finalizer == null ? null : new HarmonyMethod(typeof(Gameplay), finalizer)); }
        catch (Exception ex) { foreach (var option in affected) option.Available = false; warn($"{type.Name}.{method} 无法启用：{ex}"); }
    }
    public override void Prepare()
    {
        if (prepared || BaseScreen() == null) return;
        try { var values = AppData.GetInstance()?.sysSave_?.ints; int i = AppData.SYSSAVEI_OPEN_HIGHSPEED; if (values == null || i < 0 || i >= values.Length) return; if (values[i] == 0) values[i] = 1; prepared = true; }
        catch (Exception ex) { prepared = true; warn($"原生游戏速率选项不可用：{ex}"); }
    }
    public override void Refresh()
    {
        try
        {
            var a = BaseScreen() == nameof(GameForm) ? AppData.GetInstance() : null;
            var p = a?.player_;
            if (a?.frmGame_ == null || a.save_ == null || p?.map_ == null) { if (Ready) Leave(); Status = "进入滑雪场经营画面后可用"; return; }
            if (!installed) { active = this; Install(); installed = true; }
            int s = AppData.currentSaveSlot_;
            if (owner != a.Pointer || form != a.frmGame_.Pointer || save != a.save_.Pointer || player != p.Pointer || map != p.map_.Pointer || slot != s)
            { Reset(); Session++; (owner, form, save, player, map, slot) = (a.Pointer, a.frmGame_.Pointer, a.save_.Pointer, p.Pointer, p.map_.Pointer, s); }
            Balance = p.GetMoney(); Limit = Math.Max(MoneyLimit, Balance); Status = $"金钱 {Balance:N0}"; Ready = true; failed = false;
        }
        catch (Exception ex) { if (Ready) Leave(); Status = "暂时无法读取滑雪场数据"; if (!failed) warn(ex.ToString()); failed = true; }
    }
    public static void Detach() => active = null;
    private static void Leave() { if (active is not { } g) return; g.Ready = false; g.Session++; g.Reset(); (g.owner, g.form, g.save, g.player, g.map, g.slot) = (IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, -1); }
    private bool Owns(Player? p) { var a = AppData.GetInstance(); return !editing && p != null && a != null && a.Pointer == owner && a.frmGame_?.Pointer == form && a.save_?.Pointer == save && a.player_?.Pointer == player && p.Pointer == player && p.map_?.Pointer == map && AppData.currentSaveSlot_ == slot; }
    private bool Owns(HumanCustomer h) => h.map_?.Pointer == map && Owns(AppData.GetInstance()?.player_);
    private void Install()
    {
        Option[] all = Items.ToArray();
        Bind(typeof(AppData), nameof(AppData.LoadGame), nameof(Leave), false, all, [typeof(int), typeof(bool)]);
        Bind(typeof(AppData), nameof(AppData.NewGame), nameof(Leave), false, all,
            [typeof(int), typeof(string), typeof(bool), typeof(int), typeof(bool),
             typeof(Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<int>), typeof(int)]);
        Bind(typeof(TitleForm), nameof(TitleForm.Init), nameof(Leave), false, all, Type.EmptyTypes);
        Bind(typeof(Player), nameof(Player.AddMoney), nameof(AddMoney), false, [income, keepMoney], [typeof(int), typeof(long)]);
        Bind(typeof(Player), nameof(Player.AddResearchPoint), nameof(AddResearchSingle), false, [research, keepResearch], [typeof(int)], nameof(ResearchExit));
        Bind(typeof(Player), nameof(Player.AddResearchPoint), nameof(AddResearchTyped), false, [research, keepResearch], [typeof(int), typeof(int)], nameof(ResearchExit));
        Bind(typeof(HumanCustomer), nameof(HumanCustomer.GetMoveSpeed), nameof(Walk), true, [walk], Type.EmptyTypes);
        Bind(typeof(HumanCustomer), nameof(HumanCustomer.SubPhysical), nameof(Physical), false, [stamina], [typeof(int)]);
        Bind(typeof(HumanCustomer), nameof(HumanCustomer.AddExp), nameof(Experience), false, [exp], [typeof(Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<int>), typeof(int), typeof(int)]);
        Bind(typeof(GameForm), nameof(GameForm.GetBuildRoadPrice), nameof(Road), true, [road], Type.EmptyTypes);
        Bind(typeof(kairo.unity.form.FormManagerBase), "GetTargetFps", nameof(FrameRate), true, [gear], Type.EmptyTypes);
    }
    private static void AddMoney(Player __instance, ref long __1)
    {
        if (Live is not { } g || !g.Owns(__instance)) return;
        if (__1 < 0 && g.keepMoney.Enabled) __1 = 0;
        else if (__1 > 0 && g.income.Enabled) { long current = __instance.GetMoney(); if (current >= 0 && current < MoneyLimit) { long room = MoneyLimit - current; if (__1 < room) __1 = __1 > room / g.income.Value ? room : __1 * g.income.Value; } }
    }
    private static void Research(Player p, int type, ref int amount)
    {
        if (Live is not { } g || !g.Owns(p) || p.researchPoint_ is not { } points || type < 0 || type >= points.Length) return;
        if (amount < 0 && g.keepResearch.Enabled) amount = 0;
        else if (amount > 0 && g.research.Enabled) { int current = p.GetResearchPoint(type), max = p.GetResearchPointMax(type); if (current >= 0 && max > current && amount < max - current) amount = (int)Math.Min((long)max - current, (long)amount * g.research.Value); }
    }
    private static void AddResearchSingle(Player __instance, ref int __0) { if (researchDepth++ == 0) Research(__instance, Player.POINT_RESOURCES, ref __0); }
    private static void AddResearchTyped(Player __instance, int __0, ref int __1) { if (researchDepth++ == 0) Research(__instance, __0, ref __1); }
    private static void ResearchExit() => researchDepth = Math.Max(0, researchDepth - 1);
    private static void Walk(HumanCustomer __instance, ref float __result) { if (__result > 0 && Live is { } g && g.walk.Enabled && g.Owns(__instance)) __result *= g.walk.Value; }
    private static void Physical(HumanCustomer __instance, ref int __0) { if (__0 > 0 && Live is { } g && g.stamina.Enabled && g.Owns(__instance)) __0 = 0; }
    private static void Experience(HumanCustomer __instance, ref int __2) { if (__2 > 0 && Live is { } g && g.exp.Enabled && g.Owns(__instance)) __2 = (int)Math.Min(int.MaxValue / 2L, (long)__2 * g.exp.Value); }
    private static void Road(GameForm __instance, ref int __result) { if (__result > 0 && Live is { } g && g.road.Enabled && __instance.Pointer == g.form && g.Owns(AppData.GetInstance()?.player_)) __result = 0; }
    public override long Current(Option option) { var p = AppData.GetInstance()?.player_; return Ready && Owns(p) ? option == setMoney ? p!.GetMoney() : p!.GetResearchPoint(Player.POINT_RESOURCES) : 0; }
    public override long Maximum(Option option) { var p = AppData.GetInstance()?.player_; return Ready && Owns(p) ? option == setMoney ? Math.Max(MoneyLimit, p!.GetMoney()) : p!.GetResearchPointMax(Player.POINT_RESOURCES) : 0; }
    public override string Preview(Option action) => "";
    public override string Execute(Option action, long? amount)
    {
        var p = AppData.GetInstance()?.player_;
        if (!Cheats || !Ready || !action.Available || BaseScreen() != nameof(GameForm) || !Owns(p) || (action != setMoney && action != setResearch)) return "当前滑雪场会话不可用";
        if (amount is not long value || value < 0 || value > Maximum(action)) return "数值超出当前上限";
        try { editing = true; if (action == setMoney) p!.money_.Set(value); else p!.researchPoint_[Player.POINT_RESOURCES].Set((int)value); } finally { editing = false; }
        Balance = p!.GetMoney(); return $"当前{action.Label[2..]}   {value:N0}";
    }
}

