using form;
using game;
using HarmonyLib;
using map;
using savedata;
using ui;

namespace KairoMods;

internal sealed partial class Gameplay : Controls
{
    private static Option Boost(string name, int normal = 1, int max = 100) => new(name, $"正向效果可输入 1 至 {max} 倍", ControlKind.Factor, max) { NormalMax = normal };
    private static Option Toggle(string name, string hint) => new(name, hint, ControlKind.Switch);
    private readonly Option income = Boost("金钱收入", 2), research = Boost("研究点获得", 2), medals = Boost("奖牌获得", 2), walk = Boost("游客移动速度", 2, 5);
    private readonly Option keepMoney = Toggle("金钱不减", "支出时保留余额，原交易条件仍需满足"), keepResearch = Toggle("研究点不减", "消费时保留研究点"), keepMedals = Toggle("奖牌不减", "消费时保留奖牌"), upkeep = Toggle("设施维护免费", "免除设施维护费用");
    private readonly Option setMoney = new("设置金钱", "输入新的金钱余额", ControlKind.Amount), setMedal = new("设置奖牌", "输入新的奖牌余额", ControlKind.Amount);
    private readonly Option gear = Boost("游戏速率", 1, 5);
    public override Group Normal { get; }
    public override Group[] Groups { get; }
    private readonly Harmony hooks;
    private readonly Action<string> warn;
    private static Gameplay? active;
    private static Gameplay? Live => active is { Ready: true } g ? g : null;
    private bool installed, failed, prepared, editing;
    private IntPtr owner, form, save, map;
    private int slot = -1;
    [ThreadStatic] private static int moneyDepth, researchDepth, medalDepth;
    private const long Cap = 999_999_999;

    public Gameplay(Harmony hooks, Action<string> warn)
    {
        this.hooks = hooks; this.warn = warn;
        Normal = new("", income, research, medals, walk) { ShowZoom = true };
        Groups = [new("资金与研究", income, keepMoney, setMoney, research, keepResearch), new("奖牌与经营", medals, keepMedals, setMedal, upkeep), new("游客", walk), new("速率与缩放", gear) { ShowZoom = true }];
        SetCheats(false);
    }
    private void Bind(Type type, string name, string patch, bool after, Option[] affected, Type[] args, string? finalizer = null)
    {
        try {
            var target = AccessTools.Method(type, name, args) ?? throw new MissingMethodException(type.FullName, name);
            var handler = new HarmonyMethod(typeof(Gameplay), patch);
            hooks.Patch(target, prefix: after ? null : handler, postfix: after ? handler : null, finalizer: finalizer == null ? null : new HarmonyMethod(typeof(Gameplay), finalizer));
        } catch (Exception ex) { foreach (var option in affected) option.Available = false; warn($"{type.Name}.{name} 无法启用：{ex}"); }
    }
    public override void Prepare()
    {
        if (prepared || BaseScreen() == null) return;
        try { var values = AppData.GetInstance()?.sysSave_?.ints; int index = SystemData.SYSSAVEI_OPEN_HIGHSPEED;
            if (values == null || index < 0 || index >= values.Length || values[index] == null) return;
            if (values[index].Value == 0) values[index].Value = 1; prepared = true;
        } catch (Exception ex) { prepared = true; warn($"原生游戏速率选项不可用：{ex}"); }
    }
    public override void Refresh()
    {
        try {
            var a = BaseScreen() == nameof(GameForm) ? AppData.GetInstance() : null;
            if (a?.frmGame_ == null || a.save_ == null || a.map_ == null) { if (Ready) Leave(); Status = "进入露营地经营画面后可用"; return; }
            if (!installed) { active = this; Install(); installed = true; }
            int current = AppData.CurrentSaveSlot;
            if (owner != a.Pointer || form != a.frmGame_.Pointer || save != a.save_.Pointer || map != a.map_.Pointer || slot != current) { Reset(); Session++; (owner, form, save, map, slot) = (a.Pointer, a.frmGame_.Pointer, a.save_.Pointer, a.map_.Pointer, current); }
            Balance = Money(a); Limit = Math.Max(Cap, Balance); Status = $"金钱 {Balance:N0}"; Ready = true; failed = false;
        } catch (Exception ex) { if (Ready) Leave(); Status = "暂时无法读取露营地数据"; if (!failed) warn(ex.ToString()); failed = true; }
    }
    public static void Detach() => active = null;
    private static void Leave() { if (active is not { } g) return; g.Ready = false; g.Session++; g.Reset(); (g.owner,g.form,g.save,g.map,g.slot) = (IntPtr.Zero,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero,-1); }
    private bool Owns(AppData? a) => a != null && a.Pointer == owner && a.frmGame_?.Pointer == form && a.save_?.Pointer == save && a.map_?.Pointer == map && AppData.CurrentSaveSlot == slot && !editing;
    private static long Money(AppData a) => a.save_.lngs[SaveData.SAVEL_MONEY].Value;
    private void Install()
    {
        Option[] all = Items.ToArray();
        Bind(typeof(SaveManager), nameof(SaveManager.OnLoadGame), nameof(Leave), false, all, Type.EmptyTypes);
        Bind(typeof(SaveManager), nameof(SaveManager.OnNewGame), nameof(Leave), false, all, [typeof(Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<Il2CppSystem.Object>)]);
        Bind(typeof(TitleForm), nameof(TitleForm.Init), nameof(Leave), false, all, Type.EmptyTypes);
        Bind(typeof(AppData), nameof(AppData.AddMoney), nameof(AddMoney), false, [income,keepMoney], [typeof(long)], nameof(MoneyExit));
        Bind(typeof(AppData), nameof(AppData.SubMoney), nameof(SubMoney), false, [income,keepMoney], [typeof(long)], nameof(MoneyExit));
        Bind(typeof(AppData), nameof(AppData.AddKenkyuuPt), nameof(AddResearch), false, [research,keepResearch], [typeof(int),typeof(int),typeof(bool)], nameof(ResearchExit));
        Bind(typeof(AppData), nameof(AppData.SubKenkyuuPt), nameof(SubResearch), false, [research,keepResearch], [typeof(int),typeof(int),typeof(bool)], nameof(ResearchExit));
        Bind(typeof(AppData), nameof(AppData.AddMedal), nameof(AddMedal), false, [medals,keepMedals], [typeof(long)], nameof(MedalExit));
        Bind(typeof(AppData), nameof(AppData.SubMedal), nameof(SubMedal), false, [medals,keepMedals], [typeof(long)], nameof(MedalExit));
        Bind(typeof(Human), nameof(Human.GetMoveSpeed), nameof(Walk), true, [walk], Type.EmptyTypes);
        Bind(typeof(Building), nameof(Building.GetUpkeep), nameof(Upkeep), true, [upkeep], Type.EmptyTypes);
        Bind(typeof(kairo.unity.form.FormManagerBase), "GetTargetFps", nameof(FrameRate), true, [gear], Type.EmptyTypes);
    }
    private static long Gain(long value, long current, long maximum, Option option) { if (value <= 0 || !option.Enabled || current < 0 || current >= maximum) return value; long room = maximum - current; return value > room / option.Value ? Math.Max(value, room) : value * option.Value; }
    private static void AddMoney(AppData __instance, ref long __0) { bool outer = moneyDepth++ == 0; if (outer && Live is { } g && g.Owns(__instance)) { if (__0 < 0 && g.keepMoney.Enabled) __0 = 0; else if (g.income.Enabled && __0 > 0) __0 = Gain(__0,Money(__instance),long.MaxValue,g.income); } }
    private static void SubMoney(AppData __instance, ref long __0) { bool outer = moneyDepth++ == 0; if (outer && __0 > 0 && Live is { } g && g.Owns(__instance) && g.keepMoney.Enabled) __0 = 0; }
    private static void MoneyExit() => moneyDepth = Math.Max(0, moneyDepth - 1);
    private static void AddResearch(AppData __instance, int __0, ref int __1) { bool outer = researchDepth++ == 0; if (outer && Live is { } g && g.Owns(__instance)) { if (__1 < 0 && g.keepResearch.Enabled) __1 = 0; else if (g.research.Enabled && __1 > 0) __1 = (int)Gain(__1,__instance.GetKenkyuuPt(__0),int.MaxValue,g.research); } }
    private static void SubResearch(AppData __instance, ref int __1) { bool outer = researchDepth++ == 0; if (outer && __1 > 0 && Live is { } g && g.Owns(__instance) && g.keepResearch.Enabled) __1 = 0; }
    private static void ResearchExit() => researchDepth = Math.Max(0, researchDepth - 1);
    private static void AddMedal(AppData __instance, ref long __0) { bool outer = medalDepth++ == 0; if (outer && Live is { } g && g.Owns(__instance)) { if (__0 < 0 && g.keepMedals.Enabled) __0 = 0; else if (g.medals.Enabled && __0 > 0) __0 = Gain(__0,__instance.GetMedal(),long.MaxValue,g.medals); } }
    private static void SubMedal(AppData __instance, ref long __0) { bool outer = medalDepth++ == 0; if (outer && __0 > 0 && Live is { } g && g.Owns(__instance) && g.keepMedals.Enabled) __0 = 0; }
    private static void MedalExit() => medalDepth = Math.Max(0, medalDepth - 1);
    private static void Walk(Human __instance, ref float __result) { if (__result > 0 && Live is { } g && g.walk.Enabled && __instance.type_ == Human.TYPE_CUSTOMER && g.Owns(AppData.GetInstance()) && __instance.map_?.Pointer == g.map) __result *= g.walk.Value; }
    private static void Upkeep(Building __instance, ref int __result) { if (__result > 0 && Live is { } g && g.upkeep.Enabled && g.Owns(AppData.GetInstance()) && __instance.map_?.Pointer == g.map) __result = 0; }
    public override long Current(Option option) => Ready && AppData.GetInstance() is { } a && Owns(a) ? option == setMoney ? Money(a) : option == setMedal ? a.GetMedal() : 0 : 0;
    public override long Maximum(Option option) => Math.Max(Cap, Current(option));
    public override string Preview(Option action) => "";
    public override string Execute(Option action, long? amount)
    {
        if (!Cheats || !Ready || !action.Available || BaseScreen() != nameof(GameForm) || AppData.GetInstance() is not { } a || !Owns(a)) return "当前露营地会话不可用";
        if (action != setMoney && action != setMedal) return "当前操作不可用";
        if (amount is not long value || value < 0 || value > Maximum(action)) return "数值超出当前上限";
        long delta = value - Current(action);
        try
        {
            editing = true;
            if (action == setMoney)
            {
                if (delta > 0) a.AddMoney(delta);
                else if (delta < 0) a.SubMoney(-delta);
            }
            else
            {
                if (delta > 0) a.AddMedal(delta);
                else if (delta < 0) a.SubMedal(-delta);
            }
        }
        finally { editing = false; }
        Balance = Money(a); return $"当前{action.Label[2..]}   {Current(action):N0}";
    }
}

