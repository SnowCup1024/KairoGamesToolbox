using data;
using form;
using game;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using main;
using static KairoMods.ControlKind;

namespace KairoMods;

internal sealed partial class Gameplay : Controls
{
    private static Option Boost(string label, int normal = 1, int max = 100) =>
        new(label, $"仅放大正向增量，可输入 1 至 {max} 倍", Factor, max) { NormalMax = normal };
    private static Option Toggle(string label, string hint) => new(label, hint, Switch);

    private readonly Option moneyGain = Boost("金钱收入", 2);
    private readonly Option ticketGain = Boost("园区券获得");
    private readonly Option animalLove = Boost("动物亲密增长", 2);
    private readonly Option animalSatisfaction = Boost("动物满意增长", 2);
    private readonly Option facilityExp = Boost("设施经验", 2);
    private readonly Option visitorSpeed = Boost("游客与员工移速", 2, 5);
    private readonly Option animalSpeed = Boost("动物移速", 2, 5);
    private readonly Option blockGain = Boost("方块材料获得");
    private readonly Option chipGain = Boost("设施材料获得");
    private readonly Option itemGain = Boost("道具材料获得");
    private readonly Option digGain = Boost("挖掘点获得");
    private readonly Option staffExp = Boost("员工成长");
    private readonly Option gear = Boost("游戏速率", 1, 5);

    private readonly Option keepMoney = Toggle("金钱不减", "支付成功时保留余额，仍由游戏检查购买条件");
    private readonly Option keepTickets = Toggle("园区券不减", "使用园区券后保留余额");
    private readonly Option keepBlocks = Toggle("方块材料不减", "使用方块材料后保留库存");
    private readonly Option keepChips = Toggle("设施材料不减", "使用设施材料后保留库存");
    private readonly Option keepItems = Toggle("道具材料不减", "使用道具材料后保留库存");
    private readonly Option keepStamina = Toggle("体力不减", "使用体力后保留当前数量");
    private readonly Option steadyAnimals = Toggle("动物状态不降", "阻止动物亲密度和满意度下降");
    private readonly Option freeBuild = Toggle("免费建造", "免除设施建造金钱、挖掘点和材料消耗");
    private readonly Option freeUpkeep = Toggle("免维护费", "免除园区设施维护费用");
    private readonly Option setMoney = new("设置金钱", "输入新的园区资金余额", Amount);
    private readonly Option setTickets = new("设置园区券", "输入新的园区券数量", Amount);
    private readonly Option fillSupplies = new("补充已有材料", "将当前已有的方块、设施与道具材料补至 9999", ControlKind.Action);

    public override Group Normal { get; }
    public override Group[] Groups { get; }

    private static Gameplay? active;
    private static Gameplay? Live => active is { Ready: true } g ? g : null;
    private readonly Harmony hooks;
    private readonly Action<string> warn;
    private bool installed, failed;
    private IntPtr owner, form, save;
    private int slot = -1;
    private const long BalanceLimit = 999_999_999;
    private const int TicketLimit = 999_999;
    private const int StockLimit = 9_999;
    [ThreadStatic] private static int buildDepth;

    public Gameplay(Harmony hooks, Action<string> warn)
    {
        this.hooks = hooks;
        this.warn = warn;
        Normal = new("", moneyGain, animalLove, animalSatisfaction, facilityExp, visitorSpeed, animalSpeed)
            { ShowZoom = true };
        Groups =
        [
            new("园区经营", keepMoney, moneyGain, setMoney, ticketGain, keepTickets, setTickets, freeUpkeep),
            new("动物状态", animalLove, animalSatisfaction, steadyAnimals, animalSpeed),
            new("员工与游客", staffExp, visitorSpeed, keepStamina),
            new("建造材料", freeBuild, blockGain, keepBlocks, chipGain, keepChips),
            new("道具与设施", itemGain, keepItems, digGain, facilityExp, fillSupplies),
            new("速率与缩放", gear) { ShowZoom = true }
        ];
        SetCheats(false);
    }

    private void Bind(Type type, string method, string patch, bool after, Option[] affected,
        Type[]? arguments = null)
    {
        try
        {
            var original = AccessTools.Method(type, method, arguments ?? Type.EmptyTypes) ??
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

    private void Scope(Type type, string method, Option option)
    {
        try
        {
            var original = AccessTools.Method(type, method, Type.EmptyTypes) ??
                throw new MissingMethodException(type.Name, method);
            hooks.Patch(original,
                prefix: new HarmonyMethod(typeof(Gameplay), nameof(BeginBuild)),
                finalizer: new HarmonyMethod(typeof(Gameplay), nameof(EndBuild)));
        }
        catch (Exception ex)
        {
            option.Available = false;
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
        g.slot = -1;
    }

    public override void Prepare()
    {
        if (BaseScreen() == null) return;
        try
        {
            var values = AppData.GetInstance()?.sysSave_?.ints;
            int index = AppData.SYSSAVEI_OPEN_HIGHSPEED;
            if (values != null && index >= 0 && index < values.Length && values[index] == 0)
                values[index] = 1;
        }
        catch (Exception ex)
        {
            warn($"原生游戏速率选项不可用：{ex}");
        }
    }

    public override void Refresh()
    {
        try
        {
            var app = BaseScreen() == nameof(GameForm) ? AppData.GetInstance() : null;
            var balances = app?.save_?.lngs;
            var tickets = app?.save_?.ints;
            int moneyIndex = AppData.SAVEL_MONEY;
            int ticketIndex = AppData.SAVEI_TICKET;
            if (app?.frmGame_ == null || app.save_ == null || balances == null || tickets == null ||
                moneyIndex < 0 || moneyIndex >= balances.Length || ticketIndex < 0 || ticketIndex >= tickets.Length)
            {
                if (Ready) Leave();
                Status = "进入动物园经营画面后可用";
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

            Balance = balances[moneyIndex];
            Limit = BalanceLimit;
            Status = $"金钱 {Balance:N0}  ·  园区券 {tickets[ticketIndex]:N0}";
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

    private bool Owns(AppData? app) => app != null && app.Pointer == owner &&
        app.save_?.Pointer == save && AppData.currentSaveSlot_ == slot;

    private bool Owns(GameForm? gameForm) => gameForm != null && AppData.GetInstance() is { } app &&
        Owns(app) && app.frmGame_?.Pointer == gameForm.Pointer;

    private void Install()
    {
        Bind(typeof(AppData), nameof(AppData.LoadGame), nameof(Leave), false, [], [typeof(int)]);
        Bind(typeof(AppData), nameof(AppData.LoadGame), nameof(Leave), false, [],
            [typeof(int), typeof(bool), typeof(Il2CppStructArray<byte>)]);
        Bind(typeof(AppData), nameof(AppData.NewGame), nameof(Leave), false, [], [typeof(int), typeof(bool)]);
        Bind(typeof(TitleForm), nameof(TitleForm.Init), nameof(Leave), false, []);
        Bind(typeof(kairo.unity.form.FormManagerBase), "GetTargetFps", nameof(FrameRate), true, [gear], []);

        Bind(typeof(AppData), nameof(AppData.AddMoney), nameof(AddMoney), false, [moneyGain],
            [typeof(int), typeof(bool)]);
        Bind(typeof(AppData), nameof(AppData.SubMoney), nameof(SubMoney), false, [keepMoney, freeBuild],
            [typeof(int)]);
        Bind(typeof(AppData), nameof(AppData.AddTicket), nameof(AddTicket), false, [ticketGain], [typeof(int)]);
        Bind(typeof(AppData), nameof(AppData.SubTicket), nameof(SubTicket), false, [keepTickets], [typeof(int)]);
        Bind(typeof(AppData), nameof(AppData.UseStamina), nameof(SpendStamina), false, [keepStamina], [typeof(int)]);

        Bind(typeof(GameForm), nameof(GameForm.AddHaveBlock), nameof(AddBlock), false, [blockGain],
            [typeof(int), typeof(int)]);
        Bind(typeof(GameForm), nameof(GameForm.AddHaveChip), nameof(AddChip), false, [chipGain],
            [typeof(int), typeof(int)]);
        Bind(typeof(GameForm), nameof(GameForm.AddHaveItem), nameof(AddItem), false, [itemGain],
            [typeof(int), typeof(int)]);
        Bind(typeof(GameForm), nameof(GameForm.AddDigPoint), nameof(AddDigPoints), false, [digGain], [typeof(int)]);
        Bind(typeof(GameForm), nameof(GameForm.SubHaveBlock), nameof(SubBlock), false, [keepBlocks, freeBuild],
            [typeof(int), typeof(int)]);
        Bind(typeof(GameForm), nameof(GameForm.SubHaveChip), nameof(SubChip), false, [keepChips, freeBuild],
            [typeof(int), typeof(int)]);
        Bind(typeof(GameForm), nameof(GameForm.SubHaveItem), nameof(SubItem), false, [keepItems, freeBuild],
            [typeof(int), typeof(int)]);
        Bind(typeof(GameForm), nameof(GameForm.SubDigPoint), nameof(SubDigPoints), false, [freeBuild], [typeof(int)]);
        Bind(typeof(GameForm), nameof(GameForm.SubMedal), nameof(SubMedals), false, [freeBuild], [typeof(int)]);
        Bind(typeof(GameForm), nameof(GameForm.GetUpkeepAll), nameof(Upkeep), true, [freeUpkeep], []);
        Bind(typeof(GameForm), nameof(GameForm.SubAllMaintCost), nameof(SkipMaintenance), false, [freeUpkeep], []);
        Bind(typeof(Chip), nameof(Chip.GetBuildCost), nameof(BuildCost), true, [freeBuild], []);
        Bind(typeof(Chip), nameof(Chip.GetMaintCost), nameof(MaintenanceCost), true, [freeUpkeep], []);
        Bind(typeof(Chip), nameof(Chip.GetMaintCostTotal), nameof(MaintenanceCost), true, [freeUpkeep], []);

        Bind(typeof(Animal), nameof(Animal.AddLove), nameof(AddLove), false, [animalLove], [typeof(int)]);
        Bind(typeof(Animal), nameof(Animal.SubLove), nameof(SubLove), false, [steadyAnimals], [typeof(int)]);
        Bind(typeof(Animal), nameof(Animal.AddSatisfy), nameof(AddSatisfaction), false, [animalSatisfaction], [typeof(int)]);
        Bind(typeof(Animal), nameof(Animal.SubSatisfy), nameof(SubSatisfaction), false, [steadyAnimals], [typeof(int)]);
        Bind(typeof(Animal), nameof(Animal.Move), nameof(AnimalMove), false, [animalSpeed],
            [typeof(float), typeof(float), typeof(float), typeof(float), typeof(double)]);
        Bind(typeof(Chip), nameof(Chip.AddExp), nameof(ChipExperience), false, [facilityExp],
            [typeof(int), typeof(bool)]);
        Bind(typeof(Human), nameof(Human.AddExp), nameof(HumanExperience), false, [staffExp],
            [typeof(int), typeof(float)]);
        Bind(typeof(Human), nameof(Human.Move), nameof(VisitorMove), false, [visitorSpeed],
            [typeof(float), typeof(float), typeof(float), typeof(float), typeof(double)]);

        Scope(typeof(GameForm), nameof(GameForm.SetBlockAction), freeBuild);
        Scope(typeof(GameForm), nameof(GameForm.SetChipAction), freeBuild);
    }
}
