using data;
using form;
using game;
using HarmonyLib;
using main;
using static KairoMods.ControlKind;

namespace KairoMods;

internal sealed partial class Gameplay : Controls
{
    private static Option Boost(string label, int normal = 1, int max = 100) =>
        new(label, $"只放大正向增量，可输入 1 至 {max} 倍", Factor, max) { NormalMax = normal };
    private static Option Toggle(string label, string hint) => new(label, hint, Switch);

    private readonly Option moneyGain = Boost("资金收入", 2);
    private readonly Option pointGain = Boost("制作点数获得", 2);
    private readonly Option productionSpeed = Boost("节目制作速度", 2, 20);
    private readonly Option energyGain = Boost("艺人体力恢复", 2);
    private readonly Option staffPower = Boost("艺人与职员能力", 1, 10);
    private readonly Option itemGain = Boost("制作用品获得");
    private readonly Option staffMove = Boost("员工移速", 1, 5);
    private readonly Option gear = Boost("游戏速率", 1, 5);

    private readonly Option keepMoney = Toggle("资金不减", "支付时保留余额，仍需满足游戏原有条件");
    private readonly Option keepPoints = Toggle("制作点数不减", "消费制作点数后保留当前余额");
    private readonly Option keepEnergy = Toggle("艺人体力不减", "艺人和职员消耗体力后保留当前数量");
    private readonly Option freeContracts = Toggle("人事费用免费", "免除艺人签约、职员订单和角色升级费用");
    private readonly Option freePrograms = Toggle("节目制作与播出免费", "免除节目制作和固定播出费用");
    private readonly Option freeItems = Toggle("制作用品免费", "免除商店制作用品价格");
    private readonly Option freeFacility = Toggle("免设施维护费", "免除电视台设施维护费用");
    private readonly Option setMoney = new("设置资金", "输入新的资金余额", Amount);

    public override Group Normal { get; }
    public override Group[] Groups { get; }

    private static Gameplay? active;
    private static Gameplay? Live => active is { Ready: true } g ? g : null;
    private readonly Harmony hooks;
    private readonly Action<string> warn;
    private bool installed, failed;
    private IntPtr owner, form, save;
    private int slot;

    private const long BalanceLimit = 999_999_999_999L;

    public Gameplay(Harmony hooks, Action<string> warn)
    {
        this.hooks = hooks;
        this.warn = warn;
        Normal = new("", moneyGain, pointGain, productionSpeed, energyGain) { ShowZoom = true };
        Groups =
        [
            new("经营与预算", moneyGain, setMoney, keepMoney, pointGain, keepPoints),
            new("节目制作", productionSpeed, freePrograms, itemGain, freeItems),
            new("艺人与职员", energyGain, keepEnergy, staffPower, staffMove, freeContracts),
            new("设施与速率", freeFacility, gear) { ShowZoom = true }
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
        g.owner = g.form = g.save = IntPtr.Zero;
    }

    public override void Refresh()
    {
        try
        {
            var app = BaseScreen() == nameof(GameForm) ? AppData.GetInstance() : null;
            var balances = app?.save_?.lngs;
            int moneyIndex = AppData.SAVEL_MONEY;
            if (app?.frmGame_ == null || app.map_ == null || app.save_ == null || balances == null ||
                moneyIndex < 0 || moneyIndex >= balances.Length)
            {
                if (Ready) Leave();
                Status = "进入电视台经营画面后可用";
                return;
            }

            if (!installed)
            {
                active = this;
                Install();
                installed = true;
            }

            int currentSlot = AppData.currentSaveSlot_;
            if (owner != app.Pointer || form != app.frmGame_.Pointer || save != app.save_.Pointer || slot != currentSlot)
            {
                Reset();
                Session++;
                (owner, form, save, slot) = (app.Pointer, app.frmGame_.Pointer, app.save_.Pointer, currentSlot);
            }

            Balance = app.GetMoney();
            Limit = BalanceLimit;
            Status = $"资金 {Balance:N0}  ·  制作点数 {app.GetPoint():N0}";
            Ready = true;
            failed = false;
        }
        catch (Exception ex)
        {
            if (Ready) Leave();
            Status = "暂时无法读取电视台数据";
            if (!failed) warn(ex.ToString());
            failed = true;
        }
    }

    private bool Owns(AppData? app) => app != null && app.Pointer == owner &&
        app.save_?.Pointer == save && AppData.currentSaveSlot_ == slot;

    public override long Current(Option option) => Ready && option == setMoney && AppData.GetInstance() is { } app &&
        Owns(app) ? app.GetMoney() : Balance;

    public override long Maximum(Option option) => option == setMoney ? BalanceLimit : Limit;

    public override string Preview(Option action) => action == setMoney ? "应用到当前存档资金" : "";

    public override string Execute(Option action, long? amount)
    {
        if (!Cheats || !Ready || !action.Available || BaseScreen() != nameof(GameForm) ||
            AppData.GetInstance() is not { } app || !Owns(app)) return "当前电视台会话不可用";
        if (action != setMoney) return "当前操作不可用";
        if (amount is not long value || value < 0 || value > BalanceLimit) return "资金超出可输入范围";

        var balances = app.save_?.lngs;
        int index = AppData.SAVEL_MONEY;
        if (balances == null || index < 0 || index >= balances.Length) return "当前存档资金数据不可用";
        balances[index] = value;
        Balance = value;
        return $"当前资金   {value:N0}";
    }

    private void Install()
    {
        Bind(typeof(AppData), nameof(AppData.LoadGame), nameof(Leave), false, Items.ToArray(), [typeof(int)]);
        Bind(typeof(AppData), nameof(AppData.LoadGame), nameof(Leave), false, Items.ToArray(), [typeof(int), typeof(bool)]);
        Bind(typeof(AppData), nameof(AppData.NewGame), nameof(Leave), false, Items.ToArray(), [typeof(int), typeof(string)]);
        Bind(typeof(TitleForm), "Init", nameof(Leave), false, Items.ToArray(), []);

        Bind(typeof(AppData), nameof(AppData.AddMoney), nameof(AddMoney), false, [moneyGain], [typeof(long), typeof(int)]);
        Bind(typeof(AppData), nameof(AppData.SubMoney), nameof(SubMoney), false, [keepMoney], [typeof(long), typeof(int)]);
        Bind(typeof(AppData), nameof(AppData.AddPoint), nameof(AddPoints), false, [pointGain], [typeof(int)]);
        Bind(typeof(AppData), nameof(AppData.SubPoint), nameof(SubPoints), false, [keepPoints], [typeof(int)]);

        Bind(typeof(Character), nameof(Character.AddEnergyDecimal), nameof(AddEnergy), false,
            [energyGain, keepEnergy], [typeof(int)]);
        Bind(typeof(Character), nameof(Character.GetStatus), nameof(StaffPower), true,
            [staffPower], [typeof(int)]);
        Bind(typeof(Character), nameof(Character.GetTalentStatus), nameof(StaffPower), true,
            [staffPower], [typeof(int)]);
        Bind(typeof(ItemData), nameof(ItemData.AddStock), nameof(AddItem), false, [itemGain], [typeof(int)]);
        Bind(typeof(ItemData), nameof(ItemData.GetPrice), nameof(ItemCost), true, [freeItems], []);

        Bind(typeof(Character), nameof(Character.GetContractCost), nameof(CharacterCost), true,
            [freeContracts], []);
        Bind(typeof(Character), nameof(Character.GetOrderCost), nameof(CharacterCost), true,
            [freeContracts], []);
        Bind(typeof(Character), nameof(Character.GetLevelUpCost), nameof(CharacterCost), true,
            [freeContracts], []);
        Bind(typeof(Bangumi), nameof(Bangumi.GetDexCost), nameof(ProgramCost), true,
            [freePrograms], []);
        Bind(typeof(Bangumi), nameof(Bangumi.GetRegularCost), nameof(ProgramCost), true,
            [freePrograms], []);
        Bind(typeof(AppData), nameof(AppData.GetFacilityUpkeep), nameof(FacilityUpkeep), true,
            [freeFacility], []);

        Bind(typeof(Human), nameof(Human.GetMakingPrgTime), nameof(ProgramTime), true,
            [productionSpeed], []);
        Bind(typeof(Human), nameof(Human.GetProofPrgTime), nameof(ProgramTime), true,
            [productionSpeed], []);
        Bind(typeof(Human), nameof(Human.GetMoveSpeed), nameof(StaffMove), true,
            [staffMove], []);
        Bind(typeof(kairo.unity.form.FormManagerBase), "GetTargetFps", nameof(FrameRate), true, [gear], []);
    }
}
