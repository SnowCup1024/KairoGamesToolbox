using data;
using form;
using game;
using HarmonyLib;
using savedata;
using ui;
using GameForm = form.GameForm;

namespace KairoMods;

internal sealed partial class Gameplay : Controls
{
    private static Option Boost(string name, int normal = 1, int max = 100) =>
        new(name, $"正向效果可输入 1 至 {max} 倍", ControlKind.Factor, max) { NormalMax = normal };
    private static Option Toggle(string name, string hint) => new(name, hint, ControlKind.Switch);
    private readonly Option income = Boost("金钱收入", 2);
    private readonly Option research = Boost("研究点获得", 2);
    private readonly Option medals = Boost("奖牌获得", 2);
    private readonly Option walk = Boost("岛民移动速度", 3, 5);
    private readonly Option keepMoney = Toggle("金钱不减", "支出时保留余额，原交易条件仍需满足");
    private readonly Option keepResearch = Toggle("研究点不减", "消费时保留研究点");
    private readonly Option keepMedals = Toggle("奖牌不减", "消费时保留奖牌");
    private readonly Option setMoney = new("设置金钱", "输入新的金钱余额", ControlKind.Amount);
    private readonly Option setResearch = new("设置研究点", "输入新的研究点余额", ControlKind.Amount);
    private readonly Option setMedals = new("设置奖牌", "输入新的奖牌余额", ControlKind.Amount);
    private readonly Option facilityExp = Boost("设施经验倍率");
    private readonly Option freeRoad = Toggle("道路免费", "免除铺设道路的费用");
    private readonly Option freeUpkeep = Toggle("设施维护免费", "免除设施维护费用");
    private readonly Option fastBuild = Boost("设施施工速度", 1, 20);
    private readonly Option stamina = Toggle("岛民体力不减", "岛民消耗体力时保留当前体力");
    private readonly Option salary = Toggle("岛民工资免费", "免除岛民工资");
    private readonly Option fishing = Toggle("钓鱼抛竿免费", "免除钓鱼抛竿费用");
    private readonly Option gear = Boost("游戏速率", 1, 5);

    public override Group Normal { get; }
    public override Group[] Groups { get; }
    private readonly Harmony hooks;
    private readonly Action<string> warn;
    private static Gameplay? active;
    private static Gameplay? Live => active is { Ready: true } g ? g : null;
    private bool installed, failed, editing, prepared;
    private IntPtr owner, form, save, map;
    private int slot = -1;

    public Gameplay(Harmony hooks, Action<string> warn)
    {
        this.hooks = hooks; this.warn = warn;
        Normal = new("", income, research, medals, walk) { ShowZoom = true };
        Groups = [
            new("资金与研究", income, keepMoney, setMoney, research, keepResearch, setResearch),
            new("奖牌与钓鱼", medals, keepMedals, setMedals, fishing),
            new("岛屿设施", facilityExp, fastBuild, freeRoad, freeUpkeep),
            new("岛民", walk, stamina, salary),
            new("速率与缩放", gear) { ShowZoom = true }
        ];
        SetCheats(false);
    }

    private void Bind(Type type, string name, string patch, bool after, Option[] affected, params Type[] args)
    {
        try
        {
            var original = AccessTools.Method(type, name, args) ?? throw new MissingMethodException(type.FullName, name);
            var method = new HarmonyMethod(typeof(Gameplay), patch);
            hooks.Patch(original, prefix: after ? null : method, postfix: after ? method : null);
        }
        catch (Exception ex)
        {
            foreach (var option in affected) option.Available = false;
            warn($"{type.Name}.{name} 无法启用：{ex}");
        }
    }

    public static void Detach() => active = null;
    private static void Leave()
    {
        if (active is not { } g) return;
        g.Ready = false; g.Session++; g.Reset();
        (g.owner, g.form, g.save, g.map, g.slot) = (IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, -1);
    }
    private bool Owns(AppData? app) => app != null && app.Pointer == owner && app.frmGame_?.Pointer == form &&
        app.save_?.Pointer == save && app.map_?.Pointer == map && AppData.CurrentSaveSlot == slot;
    private bool Owns(Human human, AppData app) => Owns(app) && human.map_?.Pointer == map &&
        human.type_ == Human.TYPE_RESIDENT;
    private bool Owns(Building building, AppData app)
    {
        if (!Owns(app) || building.map_?.Pointer != map || app.map_?.buildings_ is not { } buildings) return false;
        for (int i = 0; i < buildings.Count; i++) if (buildings[i]?.Pointer == building.Pointer) return true;
        return false;
    }
    private bool Owns(ChipModel model, AppData app)
    {
        if (!Owns(app) || app.map_?.buildings_ is not { } buildings) return false;
        for (int i = 0; i < buildings.Count; i++)
            if (buildings[i]?.GetModel()?.Pointer == model.Pointer) return true;
        return false;
    }
    private static bool Current(out Gameplay g, out AppData app)
    {
        g = Live!; app = AppData.GetInstance();
        return g != null && app != null && g.Owns(app) && !g.editing;
    }

    public override void Prepare()
    {
        if (prepared || BaseScreen() == null) return;
        try
        {
            var values = AppData.GetInstance()?.sysSave_?.ints;
            int index = SystemData.SYSSAVEI_OPEN_HIGHSPEED;
            if (values == null || index < 0 || index >= values.Length || values[index] == null) return;
            if (values[index].Value == 0) values[index].Value = 1;
            prepared = true;
        }
        catch (Exception ex)
        {
            prepared = true;
            warn($"原生游戏速率选项不可用：{ex}");
        }
    }

    public override void Refresh()
    {
        try
        {
            var app = BaseScreen() == nameof(GameForm) ? AppData.GetInstance() : null;
            if (app?.frmGame_ == null || app.save_ == null || app.map_ == null)
            {
                if (Ready) Leave();
                Status = "进入岛屿经营画面后可用"; return;
            }
            if (!installed) { active = this; Install(); installed = true; }
            int current = AppData.CurrentSaveSlot;
            if (owner != app.Pointer || form != app.frmGame_.Pointer || save != app.save_.Pointer || map != app.map_.Pointer || slot != current)
            {
                Reset(); Session++;
                (owner, form, save, map, slot) = (app.Pointer, app.frmGame_.Pointer, app.save_.Pointer, app.map_.Pointer, current);
            }
            Balance = app.GetMoney(); Limit = app.GetMoneyMax();
            Status = $"金钱 {Balance:N0}";
            Ready = true; failed = false;
        }
        catch (Exception ex)
        {
            if (Ready) Leave(); Status = "暂时无法读取岛屿数据";
            if (!failed) warn(ex.ToString()); failed = true;
        }
    }

    private void Install()
    {
        Bind(typeof(SaveManager), nameof(SaveManager.OnLoadGame), nameof(Leave), false, Items.ToArray());
        Bind(typeof(SaveManager), nameof(SaveManager.OnNewGame), nameof(Leave), false, Items.ToArray(), typeof(Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<Il2CppSystem.Object>));
        Bind(typeof(TitleForm), nameof(TitleForm.Init), nameof(Leave), false, Items.ToArray());
        Bind(typeof(AppData), nameof(AppData.AddMoney), nameof(AddMoney), false, [income, keepMoney], typeof(long));
        Bind(typeof(AppData), nameof(AppData.SubMoney), nameof(SubMoney), false, [keepMoney], typeof(long));
        Bind(typeof(AppData), nameof(AppData.AddResearchPoint), nameof(AddResearch), false, [research, keepResearch], typeof(int));
        Bind(typeof(AppData), nameof(AppData.SubResearchPoint), nameof(SubResearch), false, [keepResearch], typeof(int));
        Bind(typeof(AppData), nameof(AppData.SubResearchPoint), nameof(SubResearch), false, [keepResearch], typeof(int), typeof(bool));
        Bind(typeof(AppData), nameof(AppData.AddMedal), nameof(AddMedal), false, [medals, keepMedals], typeof(int));
        Bind(typeof(AppData), nameof(AppData.SubMedal), nameof(SubMedal), false, [keepMedals], typeof(int));
        Bind(typeof(Human), nameof(Human.GetMoveSpeed), nameof(Walk), true, [walk]);
        Bind(typeof(Human), nameof(Human.SubStamina), nameof(SubStamina), false, [stamina], typeof(int));
        Bind(typeof(Human), nameof(Human.GetSalary), nameof(Salary), true, [salary]);
        Bind(typeof(ChipModel), nameof(ChipModel.AddExp), nameof(FacilityExp), false, [facilityExp], typeof(int));
        Bind(typeof(Building), nameof(Building.SubBuildWait), nameof(BuildWait), false, [fastBuild], typeof(long));
        Bind(typeof(Building), nameof(Building.GetUpkeep), nameof(Upkeep), true, [freeUpkeep]);
        Bind(typeof(GameForm), nameof(GameForm.GetBuildRoadPrice), nameof(RoadPrice), true, [freeRoad], typeof(ChipModel), typeof(bool));
        Bind(typeof(TsuriData), nameof(TsuriData.GetHurikataCost), nameof(Fishing), true, [fishing], typeof(int));
        Bind(typeof(kairo.unity.form.FormManagerBase), "GetTargetFps", nameof(FrameRate), true, [gear]);
    }

    private static long Gain(long amount, long current, long max, Option option)
    {
        if (amount <= 0 || !option.Enabled || current < 0 || max <= current) return amount;
        long room = max - current; return amount > room / option.Value ? room : amount * option.Value;
    }
    private static int Scale(int amount, Option option) => amount > 0 && option.Enabled ? (int)Math.Min((long)amount * option.Value, int.MaxValue / 2) : amount;
    private static void AddMoney(AppData __instance, ref long __0) { if (Current(out var g, out var a) && __instance.Pointer == a.Pointer) { if (__0 < 0 && g.keepMoney.Enabled) __0 = 0; else __0 = Gain(__0, a.GetMoney(), a.GetMoneyMax(), g.income); } }
    private static void SubMoney(AppData __instance, ref long __0) { if (__0 > 0 && Current(out var g, out var a) && __instance.Pointer == a.Pointer && g.keepMoney.Enabled) __0 = 0; }
    private static void AddResearch(AppData __instance, ref int __0) { if (Current(out var g, out var a) && __instance.Pointer == a.Pointer) { if (__0 < 0 && g.keepResearch.Enabled) __0 = 0; else __0 = (int)Gain(__0, a.GetResearchPoint(), a.GetResearchPointMax(), g.research); } }
    private static void SubResearch(AppData __instance, ref int __0) { if (__0 > 0 && Current(out var g, out var a) && __instance.Pointer == a.Pointer && g.keepResearch.Enabled) __0 = 0; }
    private static void AddMedal(AppData __instance, ref int __0) { if (Current(out var g, out var a) && __instance.Pointer == a.Pointer) { if (__0 < 0 && g.keepMedals.Enabled) __0 = 0; else __0 = (int)Gain(__0, a.GetMedal(), a.GetMedalMax(), g.medals); } }
    private static void SubMedal(AppData __instance, ref int __0) { if (__0 > 0 && Current(out var g, out var a) && __instance.Pointer == a.Pointer && g.keepMedals.Enabled) __0 = 0; }
    private static void Walk(Human __instance, ref float __result) { if (__result > 0 && Current(out var g, out var a) && g.walk.Enabled && g.Owns(__instance, a)) __result *= g.walk.Value; }
    private static void SubStamina(Human __instance, ref int __0) { if (__0 > 0 && Current(out var g, out var a) && g.stamina.Enabled && g.Owns(__instance, a)) __0 = 0; }
    private static void Salary(Human __instance, ref int __result) { if (__result > 0 && Current(out var g, out var a) && g.salary.Enabled && g.Owns(__instance, a)) __result = 0; }
    private static void FacilityExp(ChipModel __instance, ref int __0) { if (Current(out var g, out var a) && g.Owns(__instance, a)) __0 = Scale(__0, g.facilityExp); }
    private static void BuildWait(Building __instance, ref long __0) { if (__0 > 0 && Current(out var g, out var a) && g.fastBuild.Enabled && g.Owns(__instance, a)) __0 = __0 > long.MaxValue / g.fastBuild.Value ? long.MaxValue : __0 * g.fastBuild.Value; }
    private static void Upkeep(Building __instance, ref int __result) { if (__result > 0 && Current(out var g, out var a) && g.freeUpkeep.Enabled && g.Owns(__instance, a)) __result = 0; }
    private static void RoadPrice(GameForm __instance, ref int __result) { if (__result > 0 && Current(out var g, out _) && g.freeRoad.Enabled && __instance.Pointer == g.form) __result = 0; }
    private static void Fishing(ref int __result) { if (__result > 0 && Current(out var g, out _) && g.fishing.Enabled) __result = 0; }

    public override long Current(Option option) => Ready && AppData.GetInstance() is { } a && Owns(a) ? option == setMoney ? a.GetMoney() : option == setResearch ? a.GetResearchPoint() : option == setMedals ? a.GetMedal() : 0 : 0;
    public override long Maximum(Option option) => Ready && AppData.GetInstance() is { } a && Owns(a) ? option == setMoney ? a.GetMoneyMax() : option == setResearch ? a.GetResearchPointMax() : option == setMedals ? a.GetMedalMax() : 0 : 0;
    public override string Preview(Option action) => "";
    public override string Execute(Option action, long? amount)
    {
        if (!Cheats || !Ready || !action.Available || BaseScreen() != nameof(GameForm) || AppData.GetInstance() is not { } a || !Owns(a)) return "当前岛屿会话不可用";
        if (action != setMoney && action != setResearch && action != setMedals) return "当前操作不可用";
        if (amount is not long value || value < 0 || value > Maximum(action)) return "数值超出当前上限";
        long delta = value - Current(action);
        try
        {
            editing = true;
            if (action == setMoney) { if (delta >= 0) a.AddMoney(delta); else a.SubMoney(-delta); }
            else if (action == setResearch) { if (delta >= 0) a.AddResearchPoint((int)delta); else a.SubResearchPoint((int)-delta); }
            else { if (delta >= 0) a.AddMedal((int)delta); else a.SubMedal((int)-delta); }
        }
        finally { editing = false; }
        Balance = a.GetMoney();
        return $"当前{action.Label[2..]}   {Current(action):N0}";
    }
}


