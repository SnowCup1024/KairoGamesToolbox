using data;
using form;
using game;
using HarmonyLib;
using main;
using static KairoMods.ControlKind;
using CityPoint = game.Point;
using StockPrice = game.Owner.StockPrice;

namespace KairoMods;

internal sealed partial class Gameplay : Controls
{
    private static Option Boost(string label, int normal = 1, int max = 100) =>
        new(label, $"只放大正向增量，可输入 1 至 {max} 倍", Factor, max) { NormalMax = normal };
    private static Option Toggle(string label, string hint) => new(label, hint, Switch);

    private readonly Option moneyGain = Boost("金钱收入", 2);
    private readonly Option pointGain = Boost("都市点获得", 2);
    private readonly Option itemGain = Boost("道具库存获得", 2);
    private readonly Option happinessGain = Boost("居民幸福提升", 2);
    private readonly Option satisfactionGain = Boost("候选居民满意度", 2);
    private readonly Option stockGain = Boost("持股获得", 1);
    private readonly Option gear = Boost("游戏速率", 1, 5);

    private readonly Option keepMoney = Toggle("金钱不减", "阻止经营会话中的余额下降，仍保留原有购买条件");
    private readonly Option setMoney = new("设置金钱", "输入新的城市资金余额", Amount);
    private readonly Option keepPoints = Toggle("都市点不减", "消费都市点后保留当前数量");
    private readonly Option freeBuild = Toggle("免费建造", "免除建筑建造与地块扩展费用");
    private readonly Option keepItems = Toggle("道具不减", "使用或消耗库存道具后保留原数量");
    private readonly Option keepStocks = Toggle("持股不减", "出售股票后保留当前持股数量");
    private readonly Option freeUpkeep = Toggle("免城市维护费", "免除城市设施日常维护支出");

    public override Group Normal { get; }
    public override Group[] Groups { get; }

    private static Gameplay? active;
    private static Gameplay? Live => active is { Ready: true } g ? g : null;
    private readonly Harmony hooks;
    private readonly Action<string> warn;
    private bool installed, failed;
    private IntPtr owner, form, save;
    private int slot;
    [ThreadStatic] private static int manualMoneyDepth;

    public Gameplay(Harmony hooks, Action<string> warn)
    {
        this.hooks = hooks;
        this.warn = warn;
        Normal = new("", moneyGain, pointGain, itemGain, happinessGain, satisfactionGain) { ShowZoom = true };
        Groups =
        [
            new("城市资金与建设", keepMoney, moneyGain, setMoney, freeBuild, freeUpkeep),
            new("都市点、道具与股票", keepPoints, pointGain, keepItems, itemGain, keepStocks, stockGain),
            new("居民与满意度", happinessGain, satisfactionGain),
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
        g.owner = g.form = g.save = IntPtr.Zero;
    }

    public override void Refresh()
    {
        try
        {
            var app = BaseScreen() == nameof(GameForm) ? AppData.GetInstance() : null;
            var gameForm = app?.frmGame_;
            if (app == null || gameForm == null || gameForm.map_ == null || app.save_ == null)
            {
                if (Ready) Leave();
                Status = "进入城市经营画面后可用";
                return;
            }

            if (!installed)
            {
                active = this;
                Install();
                installed = true;
            }

            int currentSlot = AppData.currentSaveSlot_;
            if (owner != app.Pointer || form != gameForm.Pointer || save != app.save_.Pointer || slot != currentSlot)
            {
                Reset();
                Session++;
                (owner, form, save, slot) = (app.Pointer, gameForm.Pointer, app.save_.Pointer, currentSlot);
            }

            Balance = app.GetMoney();
            Limit = Math.Max(0, AppData.MONEY_MAX);
            Status = $"金钱   {Balance:N0}";
            Ready = true;
            failed = false;
        }
        catch (Exception ex)
        {
            if (Ready) Leave();
            Status = "暂时无法读取城市数据";
            if (!failed) warn(ex.ToString());
            failed = true;
        }
    }

    private bool Owns(AppData? app) => app != null && app.Pointer == owner &&
        app.frmGame_?.Pointer == form && app.save_?.Pointer == save && AppData.currentSaveSlot_ == slot;

    private void Install()
    {
        Bind(typeof(AppData), nameof(AppData.LoadGame), nameof(Leave), false, []);
        Bind(typeof(AppData), nameof(AppData.NewGame), nameof(Leave), false, []);
        Bind(typeof(TitleForm), nameof(TitleForm.Init), nameof(Leave), false, []);
        Bind(typeof(kairo.unity.form.FormManagerBase), "GetTargetFps", nameof(FrameRate), true, [gear]);

        Bind(typeof(AppData), nameof(AppData.AddMoney), nameof(AddMoney), false, [moneyGain],
            [typeof(long), typeof(bool)]);
        Bind(typeof(AppData), nameof(AppData.SetMoney), nameof(SetMoney), false, [keepMoney],
            [typeof(long)]);
        Bind(typeof(CityPoint), nameof(CityPoint.AddValue), nameof(AddPoints), false,
            [pointGain, keepPoints], [typeof(int)]);
        Bind(typeof(Item), nameof(Item.AddHaveNum), nameof(AddItem), false,
            [itemGain, keepItems], [typeof(int)]);
        Bind(typeof(Citizen), nameof(Citizen.AddHappiness), nameof(Happiness), false,
            [happinessGain], [typeof(int)]);
        Bind(typeof(PreCitizen), nameof(PreCitizen.AddSatisfaction), nameof(Satisfaction), false,
            [satisfactionGain], [typeof(int)]);
        Bind(typeof(StockPrice), nameof(StockPrice.AddHaveStockNum), nameof(AddStocks), false,
            [stockGain, keepStocks], [typeof(int)]);
        Bind(typeof(Map), nameof(Map.GetTotalCost), nameof(Upkeep), true,
            [freeUpkeep], Type.EmptyTypes);

        var buildArguments = typeof(GameForm).GetMethods(AccessTools.all).First(method =>
            method.Name == "_build" && method.GetParameters().Length == 7)
            .GetParameters().Select(parameter => parameter.ParameterType).ToArray();
        Bind(typeof(GameForm), "_build", nameof(Build), false, [freeBuild], buildArguments);
        Bind(typeof(GameForm), nameof(GameForm.GetChangeLayerCost), nameof(LayerCost), true,
            [freeBuild], Type.EmptyTypes);
        var modeType = typeof(GameForm).GetMethods(AccessTools.all).First(method =>
            method.Name == nameof(GameForm.GetChangeLayerCost) && method.GetParameters().Length == 1)
            .GetParameters()[0].ParameterType;
        Bind(typeof(GameForm), nameof(GameForm.GetChangeLayerCost), nameof(LayerCost), true,
            [freeBuild], [modeType]);
    }
}
