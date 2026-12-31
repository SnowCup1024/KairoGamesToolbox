using data;
using form;
using game;
using game.balance;
using game.character.status;
using game.component;
using game.construction;
using game.enumeration;
using game.system;
using HarmonyLib;
using main;
using savedata;
using CharacterStatus = game.character.status.Status;
using static KairoMods.ControlKind;

namespace KairoMods;

internal sealed partial class Gameplay : Controls
{
    private static Option Boost(string label, int normal = 1, int max = 100) =>
        new(label, $"只放大正向增量，可输入 1 至 {max} 倍", Factor, max) { NormalMax = normal };
    private static Option Toggle(string label, string hint) => new(label, hint, Switch);

    private readonly Option income = Boost("经营收入", 2);
    private readonly Option points = Boost("园区点数获得", 2);
    private readonly Option popularity = Boost("设施人气", 2, 5);
    private readonly Option happiness = Boost("游客幸福与娱乐", 2, 5);
    private readonly Option ticketGain = Boost("票券与建造卡获得", 1, 10);
    private readonly Option movement = Boost("游客与员工移速", 1, 5);
    private readonly Option gear = Boost("游戏速率", 1, 5);

    private readonly Option keepMoney = Toggle("金钱不减", "支付时保留园区资金，仍需满足原有余额条件");
    private readonly Option keepPoints = Toggle("园区点数不减", "兑换或消费点数后保留余额");
    private readonly Option freeConstruction = Toggle("免费建设", "免除园区建设费用，保留原有建设条件");
    private readonly Option freeUpkeep = Toggle("免设施维护费", "免除园区设施维护开支");
    private readonly Option freePayroll = Toggle("员工免薪", "免除员工工资开支");
    private readonly Option quickBuild = Toggle("立即完工", "在设施下一次更新时完成施工");
    private readonly Option keepTickets = Toggle("票券与建造卡不减", "使用各类票券和建造卡后保留库存");
    private readonly Option keepHappiness = Toggle("游客幸福不减", "游客幸福与娱乐值不会下降");
    private readonly Option setMoney = new("设置园区资金", "输入新的园区资金余额", Amount);
    private readonly Option fillTickets = new("补满票券与建造卡", "将已有类别的票券和建造卡补至 999", ControlKind.Action);

    public override Group Normal { get; }
    public override Group[] Groups { get; }

    private static Gameplay? active;
    private static Gameplay? Live => active is { Ready: true } g ? g : null;
    private readonly Harmony hooks;
    private readonly Action<string> warn;
    private bool installed, failed;
    private IntPtr owner, world, save;
    private int slot;
    private const long BalanceLimit = 999_999_999_999L;

    public Gameplay(Harmony hooks, Action<string> warn)
    {
        this.hooks = hooks;
        this.warn = warn;
        Normal = new("", income, points, popularity, happiness) { ShowZoom = true };
        Groups =
        [
            new("资金与建设", keepMoney, income, setMoney, freeConstruction, quickBuild),
            new("园区资源", points, keepPoints, ticketGain, keepTickets, fillTickets),
            new("游客与设施", popularity, happiness, keepHappiness, movement),
            new("维护与速率", freeUpkeep, freePayroll, gear) { ShowZoom = true }
        ];
        SetCheats(false);
    }

    private void Bind(Type type, string method, string patch, bool after, Option[] affected, Type[]? arguments = null)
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

    public static void Detach() => active = null;

    private static void Leave()
    {
        if (active is not { } g) return;
        g.Ready = false;
        g.Session++;
        g.Reset();
        g.owner = g.world = g.save = IntPtr.Zero;
    }

    public override void Refresh()
    {
        try
        {
            var app = BaseScreen() == nameof(GameForm) ? AppData.GetInstance() : null;
            if (app?.GameForm == null || app.World == null || app.save_ == null)
            {
                if (Ready) Leave();
                Status = "进入游乐园经营画面后可用";
                return;
            }
            if (!installed)
            {
                active = this;
                Install();
                installed = true;
            }
            int currentSlot = AppData.currentSaveSlot_;
            if (owner != app.Pointer || world != app.World.Pointer || save != app.save_.Pointer || slot != currentSlot)
            {
                Reset();
                Session++;
                (owner, world, save, slot) = (app.Pointer, app.World.Pointer, app.save_.Pointer, currentSlot);
            }
            Balance = app.GetMoney();
            Limit = BalanceLimit;
            Status = $"资金 {Balance:N0}  ·  游客 {app.GetCurrentCustomersNum():N0}  ·  人气 {app.GetPopularity():N0}";
            Ready = true;
            failed = false;
        }
        catch (Exception ex)
        {
            if (Ready) Leave();
            Status = "暂时无法读取园区数据";
            if (!failed) warn(ex.ToString());
            failed = true;
        }
    }

    private bool Owns(AppData? app) => app != null && app.Pointer == owner && app.World?.Pointer == world &&
        app.save_?.Pointer == save && AppData.currentSaveSlot_ == slot;

    private void Install()
    {
        Option[] sessionOptions = Items.ToArray();
        Bind(typeof(AppData), nameof(AppData.LoadGame), nameof(Leave), false, sessionOptions,
            [typeof(int), typeof(Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<byte>)]);
        Bind(typeof(AppData), nameof(AppData.OnGameLoaded), nameof(Leave), false, sessionOptions);
        Bind(typeof(AppData), nameof(AppData.NewGame), nameof(Leave), false, sessionOptions,
            [typeof(int), typeof(string), typeof(bool)]);

        Bind(typeof(kairo.unity.form.FormManagerBase), "GetTargetFps", nameof(FrameRate), true, [gear]);
        Bind(typeof(AppData), nameof(AppData.AddMoney), nameof(AddMoney), false, [income, keepMoney],
            [typeof(long), typeof(RecordType)]);
        Bind(typeof(AppData), nameof(AppData.SubMoney), nameof(SubMoney), false, [keepMoney],
            [typeof(long), typeof(RecordType)]);
        Bind(typeof(AppData), nameof(AppData.PayCost), nameof(PayCost), false, [freeConstruction],
            [typeof(long), typeof(RecordType), typeof(bool)]);
        Bind(typeof(AppData), nameof(AppData.AddPoint), nameof(AddPoint), false, [points]);
        Bind(typeof(AppData), nameof(AppData.SubPoint), nameof(SubPoint), false, [keepPoints]);

        Bind(typeof(AppData), nameof(AppData.AddSkipTimer), nameof(AddTicket), false, [ticketGain], [typeof(int)]);
        Bind(typeof(AppData), nameof(AppData.AddPromotionTicket), nameof(AddTicket), false, [ticketGain], [typeof(int)]);
        Bind(typeof(AppData), nameof(AppData.AddResearchTicket), nameof(AddTicket), false, [ticketGain], [typeof(int)]);
        Bind(typeof(AppData), nameof(AppData.AddConstructionCard), nameof(AddTicket), false, [ticketGain], [typeof(int)]);
        Bind(typeof(AppData), nameof(AppData.AddVipTicket), nameof(AddTicket), false, [ticketGain], [typeof(int)]);
        Bind(typeof(AppData), nameof(AppData.AddRecommendTicket), nameof(AddTicket), false, [ticketGain], [typeof(int)]);
        Bind(typeof(AppData), nameof(AppData.UseSkipTimer), nameof(UseSkipTimer), false, [keepTickets]);
        Bind(typeof(AppData), nameof(AppData.UsePromotionTicket), nameof(UsePromotionTicket), false, [keepTickets]);
        Bind(typeof(AppData), nameof(AppData.UseResearchTicket), nameof(UseResearchTicket), false, [keepTickets]);
        Bind(typeof(AppData), nameof(AppData.UseConstructionCard), nameof(UseConstructionCard), false, [keepTickets]);
        Bind(typeof(AppData), nameof(AppData.UseVipTicket), nameof(UseVipTicket), false, [keepTickets]);
        Bind(typeof(AppData), nameof(AppData.UseRecommendTicket), nameof(UseRecommendTicket), false, [keepTickets]);

        Bind(typeof(ParkSystem), nameof(ParkSystem.CalcTotalUpkeep), nameof(Upkeep), true, [freeUpkeep]);
        Bind(typeof(ParkSystem), nameof(ParkSystem.CalcTotalLaborCost), nameof(Payroll), true, [freePayroll]);
        Bind(typeof(ConstructionBase), nameof(ConstructionBase.Update), nameof(Build), false, [quickBuild]);
        Bind(typeof(PopularitySystem), nameof(PopularitySystem.CalcFinalPopularity), nameof(Popularity), true,
            [popularity], [typeof(int), typeof(int), typeof(int)]);
        Bind(typeof(CharacterStatus), nameof(CharacterStatus.AddValue), nameof(AddStatus), false, [happiness], [typeof(int)]);
        Bind(typeof(CharacterStatus), nameof(CharacterStatus.SubValue), nameof(SubStatus), false, [keepHappiness], [typeof(int)]);
        Bind(typeof(TaskComponent), nameof(TaskComponent.Move), nameof(Move), false, [movement],
            [typeof(kairo.unity.type.PointF), typeof(float), typeof(kairo.unity.type.PointF)]);
    }

    public override long Current(Option option)
    {
        if (option != setMoney || !Ready || AppData.GetInstance() is not { } app || !Owns(app) || app.save_?.lngs is not { } values)
            return Balance;
        int index = AppData.SAVEL_MONEY;
        return index >= 0 && index < values.Length ? values[index] : 0;
    }

    public override long Maximum(Option option) => option == setMoney ? BalanceLimit : base.Maximum(option);

    public override string Preview(Option action) => action == fillTickets ? "每类票券与建造卡补至 999" : "";

    public override string Execute(Option action, long? amount)
    {
        if (!Cheats || !Ready || !action.Available || BaseScreen() != nameof(GameForm) ||
            AppData.GetInstance() is not { } app || !Owns(app) || app.save_ == null)
            return "当前游乐园会话不可用";

        if (action == setMoney)
        {
            if (amount is not long value || value < 0 || value > BalanceLimit || app.save_.lngs == null)
                return "资金超出可输入范围";
            int index = AppData.SAVEL_MONEY;
            if (index < 0 || index >= app.save_.lngs.Length) return "资金数据不可用";
            app.save_.lngs[index] = value;
            Balance = value;
            return $"当前园区资金   {value:N0}";
        }
        if (action != fillTickets || app.save_.ints == null) return "当前操作不可用";

        int changed = 0;
        foreach (int index in TicketIndices())
        {
            if (index < 0 || index >= app.save_.ints.Length) continue;
            if (app.save_.ints[index] >= 999) continue;
            app.save_.ints[index] = 999;
            changed++;
        }
        return changed > 0 ? $"已补满 {changed} 类票券与建造卡" : "票券与建造卡已达到补充上限";
    }

    private static int[] TicketIndices() =>
    [
        AppData.SAVEI_SKIP_TIMER,
        AppData.SAVEI_PROMOTION_TICKET,
        AppData.SAVEI_RESEARCH_TICKET_NUM,
        AppData.SAVEI_CONSTRUCTION_SPEED_UP_CARD,
        AppData.SAVEI_VIP_TICKET,
        AppData.SAVEI_RECOMMEND_TICKET
    ];

    private static long GainLong(long delta, long current, Option option)
    {
        if (delta <= 0 || !option.Enabled || current < 0 || current >= BalanceLimit) return delta;
        long room = BalanceLimit - current;
        return delta > room / option.Value ? room : delta * option.Value;
    }

    private static int ScaleInt(int delta, Option option)
    {
        if (delta <= 0 || !option.Enabled || delta >= int.MaxValue / 2) return delta;
        return (int)Math.Min(int.MaxValue / 2L, (long)delta * option.Value);
    }

    private static void AddMoney(AppData __instance, ref long __0)
    {
        if (Live is not { } g || !g.Owns(__instance)) return;
        if (__0 < 0 && g.keepMoney.Enabled) __0 = 0;
        else if (__0 > 0) __0 = GainLong(__0, __instance.GetMoney(), g.income);
    }

    private static void SubMoney(AppData __instance, ref long __0)
    {
        if (__0 > 0 && Live is { } g && g.Owns(__instance) && g.keepMoney.Enabled) __0 = 0;
    }

    private static void PayCost(AppData __instance, ref long __0, RecordType __1)
    {
        if (__0 > 0 && __1 == RecordType.Construction && Live is { } g && g.Owns(__instance) && g.freeConstruction.Enabled)
            __0 = 0;
    }

    private static void AddPoint(AppData __instance, ref int __1)
    {
        if (__1 > 0 && Live is { } g && g.Owns(__instance)) __1 = ScaleInt(__1, g.points);
    }

    private static void SubPoint(AppData __instance, ref int __1)
    {
        if (__1 > 0 && Live is { } g && g.Owns(__instance) && g.keepPoints.Enabled) __1 = 0;
    }

    private static void AddTicket(ref int __0)
    {
        if (__0 > 0 && Live is { } g && g.ticketGain.Enabled) __0 = ScaleInt(__0, g.ticketGain);
    }

    private static bool KeepTicket(ref bool result, int stock)
    {
        if (Live is not { } g || !g.keepTickets.Enabled) return true;
        result = stock > 0;
        return false;
    }

    private static bool UseSkipTimer(AppData __instance, ref bool __result) =>
        KeepTicket(ref __result, __instance.GetSkipTimersStock());

    private static bool UsePromotionTicket(AppData __instance, ref bool __result) =>
        KeepTicket(ref __result, __instance.GetPromotionTicketsStock());

    private static bool UseResearchTicket(AppData __instance, ref bool __result) =>
        KeepTicket(ref __result, __instance.GetResearchTicketsStock());

    private static bool UseConstructionCard(AppData __instance, ref bool __result) =>
        KeepTicket(ref __result, __instance.GetConstructionCardsStock());

    private static bool UseVipTicket(AppData __instance, ref bool __result) =>
        KeepTicket(ref __result, __instance.GetVipTicket());

    private static bool UseRecommendTicket(AppData __instance, ref bool __result) =>
        KeepTicket(ref __result, __instance.GetRecommendTicket());

    private static void Upkeep(ref long __result)
    {
        if (__result > 0 && Live is { } g && g.Owns(AppData.GetInstance()) && g.freeUpkeep.Enabled) __result = 0;
    }

    private static void Payroll(ref long __result)
    {
        if (__result > 0 && Live is { } g && g.Owns(AppData.GetInstance()) && g.freePayroll.Enabled) __result = 0;
    }

    private static void Build(ConstructionBase __instance)
    {
        if (Live is { } g && g.Owns(AppData.GetInstance()) && g.quickBuild.Enabled &&
            !__instance.IsCompleted && __instance.remainingTime_ > 1)
            __instance.remainingTime_ = 1;
    }

    private static void Popularity(ref int __result)
    {
        if (__result > 0 && Live is { } g && g.Owns(AppData.GetInstance()) && g.popularity.Enabled)
            __result = ScaleInt(__result, g.popularity);
    }

    private static void AddStatus(CharacterStatus __instance, ref int __0)
    {
        if (__0 <= 0 || Live is not { } g || !g.happiness.Enabled || !g.Owns(AppData.GetInstance()) ||
            __instance.Type != StatusType.Happiness && __instance.Type != StatusType.Fun) return;
        int current = __instance.Value;
        int maximum = __instance.MaxValue;
        if (current >= 0 && current < maximum)
            __0 = Math.Min(maximum - current, ScaleInt(__0, g.happiness));
    }

    private static void SubStatus(CharacterStatus __instance, ref int __0)
    {
        if (__0 > 0 && Live is { } g && g.Owns(AppData.GetInstance()) && g.keepHappiness.Enabled &&
            (__instance.Type == StatusType.Happiness || __instance.Type == StatusType.Fun)) __0 = 0;
    }

    private static void Move(TaskComponent __instance, ref float __1)
    {
        if (__1 > 0 && Live is { } g && g.Owns(AppData.GetInstance()) && g.movement.Enabled)
            __1 *= g.movement.Value;
    }
}
