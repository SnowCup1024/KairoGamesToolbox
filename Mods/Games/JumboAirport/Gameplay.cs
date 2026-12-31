using data;
using form;
using game;
using HarmonyLib;
using map;
using savedata;
using ui;
using static KairoMods.ControlKind;

namespace KairoMods;

internal sealed partial class Gameplay : Controls
{
    private static Option Boost(string label, int normal = 1, int max = 100) =>
        new(label, $"只放大正向增量，可输入 1 至 {max} 倍", Factor, max) { NormalMax = normal };
    private static Option Toggle(string label, string hint) => new(label, hint, Switch);

    private readonly Option moneyGain = Boost("金钱收入", 2);
    private readonly Option pointGain = Boost("机场点数", 2);
    private readonly Option staffSpeed = Boost("员工移速", 2, 5);
    private readonly Option itemGain = Boost("物资补货");
    private readonly Option researchSpeed = Boost("研发速度", 1, 5);
    private readonly Option planeService = Boost("飞机改装速度", 1, 5);
    private readonly Option gear = Boost("游戏速率", 1, 5);

    private readonly Option keepMoney = Toggle("金钱不减", "支付时保留余额，仍需满足原有购买条件");
    private readonly Option keepPoints = Toggle("机场点数不减", "支付时保留点数，仍需满足原有条件");
    private readonly Option setMoney = new("设置金钱", "输入新的金钱余额", Amount);
    private readonly Option setPoints = new("设置机场点数", "输入新的机场点数", Amount);
    private readonly Option keepItems = Toggle("物资不减", "使用或消耗物资后保留原有库存");
    private readonly Option freeItems = Toggle("免费购买物资", "免除物资购买费用");
    private readonly Option freeResearch = Toggle("免费研发", "免除物资研发费用");
    private readonly Option fastResearch = Toggle("研发立即完成", "将研发剩余时间压缩至一个时间单位");
    private readonly Option freeBuild = Toggle("免费建设", "免除设施建设费用，保留原有建设条件");
    private readonly Option freeUpkeep = Toggle("免机场维护费", "免除机场设施维护费用");
    private readonly Option freePlane = Toggle("免费购买飞机", "免除飞机购买费用");
    private readonly Option freePlaneUpgrade = Toggle("免费飞机改装", "免除飞机容量与服务改装费用");

    public override Group Normal { get; }
    public override Group[] Groups { get; }

    private static Gameplay? active;
    private static Gameplay? Live => active is { Ready: true } g ? g : null;
    private readonly Harmony hooks;
    private readonly Action<string> warn;
    private bool prepared, installed, failed;
    private IntPtr owner, form, save;
    private int slot;

    private const long BalanceLimit = 999_999_999_999L;

    public Gameplay(Harmony hooks, Action<string> warn)
    {
        this.hooks = hooks;
        this.warn = warn;
        Normal = new("", moneyGain, pointGain, staffSpeed) { ShowZoom = true };
        Groups =
        [
            new("资金与物资", keepMoney, moneyGain, setMoney, keepPoints, pointGain, setPoints,
                keepItems, itemGain, freeItems),
            new("建设与维护", freeBuild, freeUpkeep),
            new("研发与机队", freeResearch, researchSpeed, fastResearch, freePlane, freePlaneUpgrade,
                planeService),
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
                throw new MissingMethodException(type.Name, method);
            var handler = new HarmonyMethod(typeof(Gameplay), patch);
            hooks.Patch(original, prefix: after ? null : handler, postfix: after ? handler : null);
        }
        catch (Exception ex)
        {
            foreach (var option in affected) option.Available = false;
            warn($"{type.Name}.{method} 无法启用：{ex}");
        }
    }

    public override void Prepare()
    {
        if (prepared || BaseScreen() == null) return;
        try
        {
            var values = AppData.GetInstance()?.sysSave_?.ints;
            int index = SystemData.SYSSAVEI_OPEN_HIGHSPEED;
            if (values == null || index < 0 || index >= values.Length) return;
            if (values[index] == 0) values[index] = 1;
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
            var balances = app?.save_?.lngs;
            int moneyIndex = SaveData.SAVEL_MONEY;
            if (app?.frmGame_ == null || app.map_ == null || app.save_ == null || balances == null ||
                moneyIndex < 0 || moneyIndex >= balances.Length)
            {
                if (Ready) Leave();
                Status = "进入机场经营画面后可用";
                return;
            }

            if (!installed)
            {
                active = this;
                Install();
                installed = true;
            }
            if (owner != app.Pointer || form != app.frmGame_.Pointer || save != app.save_.Pointer ||
                slot != AppData.currentSaveSlot_)
            {
                Reset();
                Session++;
                (owner, form, save, slot) =
                    (app.Pointer, app.frmGame_.Pointer, app.save_.Pointer, AppData.currentSaveSlot_);
            }

            Balance = balances[moneyIndex];
            Limit = BalanceLimit;
            long points = SaveData.SAVEL_POINT >= 0 && SaveData.SAVEL_POINT < balances.Length
                ? balances[SaveData.SAVEL_POINT] : 0;
            Status = $"金钱 {Balance:N0}  ·  机场点数 {points:N0}";
            Ready = true;
            failed = false;
        }
        catch (Exception ex)
        {
            if (Ready) Leave();
            Status = "暂时无法读取机场数据";
            if (!failed) warn(ex.ToString());
            failed = true;
        }
    }

    public static void Detach() => active = null;

    private static void Leave()
    {
        if (active is not { } g) return;
        g.Ready = false;
        g.Session++;
        g.Reset();
        g.owner = g.form = g.save = IntPtr.Zero;
        g.slot = -1;
    }

    private bool Owns(AppData? app) => app != null && owner != IntPtr.Zero &&
        app.Pointer == owner && app.frmGame_?.Pointer == form && app.save_?.Pointer == save &&
        AppData.currentSaveSlot_ == slot;

    private void Install()
    {
        Bind(typeof(SaveManager), nameof(SaveManager.OnLoadGame), nameof(Leave), false, []);
        Bind(typeof(SaveManager), nameof(SaveManager.OnNewGame), nameof(Leave), false, []);
        Bind(typeof(TitleForm), nameof(TitleForm.Init), nameof(Leave), false, []);

        Bind(typeof(AppData), nameof(AppData.AddMoney), nameof(AddMoney), false,
            [moneyGain, keepMoney], [typeof(long), typeof(int)]);
        Bind(typeof(AppData), nameof(AppData.SubMoney), nameof(SubMoney), false,
            [keepMoney], [typeof(long), typeof(int)]);
        Bind(typeof(AppData), nameof(AppData.AddPoint), nameof(AddPoints), false,
            [pointGain, keepPoints], [typeof(long)]);
        Bind(typeof(AppData), nameof(AppData.SubPoint), nameof(SubPoints), false,
            [keepPoints], [typeof(long)]);

        Bind(typeof(GameForm), nameof(GameForm.GetBuildPrice), nameof(BuildPrice), true,
            [freeBuild], [typeof(ChipModel)]);
        Bind(typeof(AppData), nameof(AppData.GetTotalUpkeep), nameof(Upkeep), true,
            [freeUpkeep]);

        Bind(typeof(ItemData), nameof(ItemData.GetPurchaseCost), nameof(ItemCost), true,
            [freeItems]);
        Bind(typeof(ItemData), nameof(ItemData.GetResearchCost), nameof(ResearchCost), true,
            [freeResearch]);
        Bind(typeof(ItemData), nameof(ItemData.GetResearchTime), nameof(ResearchTime), true,
            [fastResearch]);
        Bind(typeof(ItemData), nameof(ItemData.AddStock), nameof(AddStock), false,
            [itemGain], [typeof(int), typeof(bool)]);
        Bind(typeof(ItemData), nameof(ItemData.SubStock), nameof(SubStock), false,
            [keepItems], [typeof(int)]);

        Bind(typeof(AirplaneData), nameof(AirplaneData.GetImproveCapacityCost), nameof(PlaneUpgradeCost), true,
            [freePlaneUpgrade]);
        Bind(typeof(AirplaneData), nameof(AirplaneData.GetImproveQualityCost), nameof(PlaneUpgradeCost), true,
            [freePlaneUpgrade]);
        Bind(typeof(AirplaneData), nameof(AirplaneData.GetImproveTime), nameof(PlaneImproveTime), true,
            [planeService]);
        Bind(typeof(Airplane), nameof(Airplane.GetPurchasePrice), nameof(PlanePurchaseCost), true,
            [freePlane]);

        Bind(typeof(Human), nameof(Human.GetMoveSpeed), nameof(StaffWalk), true,
            [staffSpeed]);
        Bind(typeof(kairo.unity.form.FormManagerBase), "GetTargetFps", nameof(FrameRate), true, [gear]);
    }
}
