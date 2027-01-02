using data;
using form;
using game;
using HarmonyLib;
using main;
using GameForm = form.GameForm;

namespace KairoMods;

internal static class GameInfo
{
    public const string Id = "snowcup.kairomods.pocketharvest";
    public const string Process = "KairoGames.exe";
    public const string Title = "晴空农场物语";
    public const int Height = 920;
}

internal sealed partial class Gameplay : Controls
{
    private static Option Boost(string name, int normal = 1, int max = 100) =>
        new(name, $"可输入 1 至 {max} 倍", ControlKind.Factor, max) { NormalMax = normal };
    private static Option Toggle(string name, string hint) => new(name, hint, ControlKind.Switch);

    private readonly Option moneyGain = Boost("金钱收入", 2);
    private readonly Option researchGain = Boost("研究点获得", 2);
    private readonly Option moveSpeed = Boost("农场员工移速", 3, 5);
    private readonly Option growth = Boost("作物生长速度", 2, 20);
    private readonly Option yield = Boost("农田产量", 2, 20);
    private readonly Option keepMoney = Toggle("金钱不减", "支出时保留余额，原有交易条件仍需满足");
    private readonly Option setMoney = new("设置金钱", "输入新的金钱余额", ControlKind.Amount);
    private readonly Option keepResearch = Toggle("研究点不减", "消费时保留研究点，原有条件仍需满足");
    private readonly Option setResearch = new("设置研究点", "输入新的研究点余额", ControlKind.Amount);
    private readonly Option keepStamina = Toggle("员工体力不减", "农场员工消耗体力时保留体力");
    private readonly Option freeSalary = Toggle("员工工资免费", "免除农场员工工资");
    private readonly Option freeRoad = Toggle("道路免费", "免除铺设道路费用");
    private readonly Option gear = Boost("游戏速率", 1, 5);
    private const long MoneyLimit = 999_999_999_999L;
    private const int ResearchLimit = 999_999_999;

    private static Gameplay? active;
    private static Gameplay? Live => active is { Ready: true } g ? g : null;
    private readonly Harmony hooks;
    private readonly Action<string> warn;
    private bool installed, failed, prepared;
    private IntPtr owner, form, save;
    private int slot = -1;
    public override Group Normal { get; }
    public override Group[] Groups { get; }

    public Gameplay(Harmony hooks, Action<string> warn)
    {
        this.hooks = hooks;
        this.warn = warn;
        Normal = new("", moneyGain, researchGain, moveSpeed, growth, yield) { ShowZoom = true };
        Groups =
        [
            new("资金与研究", keepMoney, moneyGain, setMoney, keepResearch, researchGain, setResearch),
            new("农田与作物", growth, yield, freeRoad),
            new("农场员工", moveSpeed, keepStamina, freeSalary),
            new("速率与缩放", gear) { ShowZoom = true }
        ];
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

    private void Bind(Type type, string method, string patch, bool after, Option[] affected, Type[] args)
    {
        try
        {
            var target = AccessTools.Method(type, method, args) ?? throw new MissingMethodException(type.FullName, method);
            var handler = new HarmonyMethod(typeof(Gameplay), patch);
            hooks.Patch(target, prefix: after ? null : handler, postfix: after ? handler : null);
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
            var app = BaseScreen() == nameof(GameForm) ? AppData.GetInstance() : null;
            var values = app?.save_?.ints;
            var money = app?.save_?.lngs;
            var sys = app?.sysSave_?.ints;
            if (app?.frmGame_ == null || values == null || money == null || sys == null ||
                AppData.SAVEI_RESEARCH_POINT < 0 || AppData.SAVEI_RESEARCH_POINT >= values.Length ||
                AppData.SAVEL_MONEY < 0 || AppData.SAVEL_MONEY >= money.Length ||
                AppData.SYSSAVEI_CURRENT_SAVE < 0 || AppData.SYSSAVEI_CURRENT_SAVE >= sys.Length)
            {
                if (Ready) Leave();
                Status = "进入农场经营画面后可用";
                return;
            }
            if (!installed) { active = this; Install(); installed = true; }
            int currentSlot = sys[AppData.SYSSAVEI_CURRENT_SAVE];
            if (owner != app.Pointer || form != app.frmGame_.Pointer || save != app.save_!.Pointer || slot != currentSlot)
            {
                Reset(); Session++;
                (owner, form, save, slot) = (app.Pointer, app.frmGame_.Pointer, app.save_.Pointer, currentSlot);
            }
            Balance = money[AppData.SAVEL_MONEY];
            Limit = Math.Max(Balance, MoneyLimit);
            Status = $"金钱 {Balance:N0}";
            Ready = true;
            failed = false;
        }
        catch (Exception ex)
        {
            if (Ready) Leave();
            Status = "暂时无法读取农场数据";
            if (!failed) warn(ex.ToString());
            failed = true;
        }
    }

    public static void Detach() => active = null;
    private static void Leave()
    {
        if (active is not { } g) return;
        g.Ready = false; g.Session++; g.Reset();
        (g.owner, g.form, g.save, g.slot) = (IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, -1);
    }
    private bool Owns(AppData? app) => app != null && app.Pointer == owner && app.frmGame_?.Pointer == form &&
        app.save_?.Pointer == save && app.sysSave_?.ints is { } sys && AppData.SYSSAVEI_CURRENT_SAVE >= 0 &&
        AppData.SYSSAVEI_CURRENT_SAVE < sys.Length && sys[AppData.SYSSAVEI_CURRENT_SAVE] == slot;
    private bool Owns(Human human, AppData app) => Owns(app) &&
        (human.type_ == Human.TYPE_RESIDENT || human.type_ == Human.TYPE_ROBOT) &&
        human.id_ >= 0 && app.GetHuman(human.id_)?.Pointer == human.Pointer;
    private bool Owns(Block block, AppData app) => Owns(app) &&
        block.id_ >= 0 && app.GetBlock(block.id_)?.Pointer == block.Pointer;
    private bool Owns(CropData crop, AppData app) => Owns(app) && app.cropData_ is { } list &&
        crop.id_ >= 0 && crop.id_ < list.Length && list[crop.id_]?.Pointer == crop.Pointer;

    private void Install()
    {
        Bind(typeof(AppData), nameof(AppData.LoadGame), nameof(Leave), false, Items.ToArray(), [typeof(int), typeof(bool)]);
        Bind(typeof(AppData), nameof(AppData.LoadGame), nameof(Leave), false, Items.ToArray(), [typeof(int)]);
        Bind(typeof(AppData), nameof(AppData.NewGame), nameof(Leave), false, Items.ToArray(), [typeof(int), typeof(string)]);
        Bind(typeof(TitleForm), nameof(TitleForm.Init), nameof(Leave), false, Items.ToArray(), []);
        Bind(typeof(AppData), nameof(AppData.AddMoney), nameof(AddMoney), false, [moneyGain, keepMoney], [typeof(long), typeof(int)]);
        Bind(typeof(AppData), nameof(AppData.SubMoney), nameof(SubMoney), false, [keepMoney], [typeof(long), typeof(int)]);
        Bind(typeof(AppData), nameof(AppData.AddResearchPoint), nameof(AddResearch), false, [researchGain, keepResearch], [typeof(int)]);
        Bind(typeof(AppData), nameof(AppData.SubResearchPoint), nameof(SubResearch), false, [keepResearch], [typeof(int)]);
        Bind(typeof(Human), nameof(Human.GetMoveSpeed), nameof(Walk), true, [moveSpeed], []);
        Bind(typeof(Human), nameof(Human.SubStamina), nameof(SpendStamina), false, [keepStamina], [typeof(int)]);
        Bind(typeof(Human), nameof(Human.GetSalary), nameof(Salary), true, [freeSalary], []);
        Bind(typeof(CropData), nameof(CropData.GetGrowFrame), nameof(GrowFrame), true, [growth], []);
        Bind(typeof(Block), nameof(Block.GetQuantity), nameof(Quantity), true, [yield], [typeof(bool), typeof(bool)]);
        Bind(typeof(GameForm), nameof(GameForm.GetBuildRoadPrice), nameof(RoadPrice), true, [freeRoad], []);
        Bind(typeof(kairo.unity.form.FormManagerBase), "GetTargetFps", nameof(FrameRate), true, [gear], []);
    }

    private static long Gain(long amount, long current, long max, Option option)
    {
        if (amount <= 0 || !option.Enabled || current < 0) return amount;
        if (current >= max) return amount;
        long room = max - current;
        return amount > room / option.Value ? Math.Max(amount, room) : amount * option.Value;
    }
    private static int Scale(int amount, Option option) => amount <= 0 || !option.Enabled ? amount :
        (int)Math.Max(amount, Math.Min(int.MaxValue / 2L, (long)amount * option.Value));
    private static void AddMoney(AppData __instance, ref long __0)
    {
        if (Live is not { } g || !g.Owns(__instance)) return;
        if (__0 < 0 && g.keepMoney.Enabled) __0 = 0;
        else __0 = Gain(__0, __instance.save_.lngs[AppData.SAVEL_MONEY], MoneyLimit, g.moneyGain);
    }
    private static void SubMoney(AppData __instance, ref long __0)
    { if (__0 > 0 && Live is { } g && g.keepMoney.Enabled && g.Owns(__instance)) __0 = 0; }
    private static void AddResearch(AppData __instance, ref int __0)
    {
        if (Live is not { } g || !g.Owns(__instance)) return;
        if (__0 < 0 && g.keepResearch.Enabled) __0 = 0;
        else __0 = (int)Gain(__0, __instance.save_.ints[AppData.SAVEI_RESEARCH_POINT], ResearchLimit, g.researchGain);
    }
    private static void SubResearch(AppData __instance, ref int __0)
    { if (__0 > 0 && Live is { } g && g.keepResearch.Enabled && g.Owns(__instance)) __0 = 0; }
    private static void Walk(Human __instance, ref float __result)
    { if (__result > 0 && Live is { } g && g.moveSpeed.Enabled && AppData.GetInstance() is { } app && g.Owns(__instance, app)) __result *= g.moveSpeed.Value; }
    private static void SpendStamina(Human __instance, ref int __0)
    { if (__0 > 0 && Live is { } g && g.keepStamina.Enabled && AppData.GetInstance() is { } app && g.Owns(__instance, app)) __0 = 0; }
    private static void Salary(Human __instance, ref int __result)
    { if (__result > 0 && Live is { } g && g.freeSalary.Enabled && AppData.GetInstance() is { } app && g.Owns(__instance, app)) __result = 0; }
    private static void GrowFrame(CropData __instance, ref int __result)
    { if (__result > 1 && Live is { } g && g.growth.Enabled && AppData.GetInstance() is { } app && g.Owns(__instance, app)) __result = Math.Max(1, __result / g.growth.Value); }
    private static void Quantity(Block __instance, ref int __result)
    { if (__result > 0 && Live is { } g && g.yield.Enabled && AppData.GetInstance() is { } app && g.Owns(__instance, app) && __instance.crop_ is { } crop && g.Owns(crop, app)) __result = Scale(__result, g.yield); }
    private static void RoadPrice(GameForm __instance, ref int __result)
    { if (__result > 0 && Live is { } g && g.freeRoad.Enabled && AppData.GetInstance() is { } app && g.Owns(app) && __instance.Pointer == g.form) __result = 0; }

    public override long Current(Option option)
    {
        if (!Ready || AppData.GetInstance() is not { } app || !Owns(app)) return 0;
        return option == setMoney ? app.save_.lngs[AppData.SAVEL_MONEY] : option == setResearch ? app.save_.ints[AppData.SAVEI_RESEARCH_POINT] : 0;
    }
    public override long Maximum(Option option) => option == setMoney ? Math.Max(MoneyLimit, Current(option)) : ResearchLimit;
    public override string Preview(Option action) => "";
    public override string Execute(Option action, long? amount)
    {
        if (!Cheats || !Ready || !action.Available || BaseScreen() != nameof(GameForm) ||
            AppData.GetInstance() is not { } app || !Owns(app)) return "当前农场会话不可用";
        if (action != setMoney && action != setResearch) return "当前操作不可用";
        if (amount is not long value || value < 0 || value > Maximum(action)) return "数值超出可输入范围";
        if (action == setMoney) { app.save_.lngs[AppData.SAVEL_MONEY] = value; Balance = value; }
        else app.save_.ints[AppData.SAVEI_RESEARCH_POINT] = (int)value;
        return $"当前{action.Label[2..]}   {value:N0}";
    }
}


