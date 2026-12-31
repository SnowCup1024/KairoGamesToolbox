using data;
using form;
using game;
using HarmonyLib;
using savedata;
using ui;
using static KairoMods.ControlKind;
using GameForm = form.GameForm;

namespace KairoMods;

internal static class GameInfo
{
    public const string Id = "snowcup.kairomods.fashionmall";
    public const string Process = "KairoGames.exe";
    public const string Title = "时尚购物中心物语";
    public const int Height = 920;
}

internal sealed partial class Gameplay : Controls
{
    private static Option Boost(string label, int normal = 1, int max = 100) =>
        new(label, $"正向增量倍率 · 输入 1 至 {max} 倍", Factor, max) { NormalMax = normal };
    private static Option Toggle(string label, string hint) => new(label, hint, Switch);

    private readonly Option keepMoney = Toggle("金钱不减", "支付时保留余额，仍需满足原有交易条件");
    private readonly Option money = Boost("金钱收入", 2);
    private readonly Option setMoney = new("设置金钱", "输入新的资金余额", Amount);
    private readonly Option keepPoint = Toggle("点数不减", "消费点数时保留余额，仍需满足原有条件");
    private readonly Option points = Boost("点数获得", 2);
    private readonly Option setPoints = new("设置点数", "输入新的点数余额", Amount);
    private readonly Option freeBuild = Toggle("免费建造", "免除设施建造费用，保留建造条件");
    private readonly Option freeInvest = Toggle("投资免点数", "免除投资项目的点数费用");
    private readonly Option freeUpkeep = Toggle("免设施维护费", "免除已建成设施的维护费用");
    private readonly Option freeItems = Toggle("商店道具免费", "免除普通商店道具的购买费用");
    private readonly Option keepItems = Toggle("道具库存不减", "购买或使用道具时保留现有库存");
    private readonly Option items = Boost("道具入库倍率", 2);
    private readonly Option freeMake = Toggle("服装制作免成本", "免除自动制作服装的金钱费用");
    private readonly Option keepClothes = Toggle("服装库存不减", "服装售出时保留已有库存");
    private readonly Option quality = Boost("服装品质成长", 2);
    private readonly Option popularity = Boost("服装人气成长", 2);
    private readonly Option sales = Boost("服装销量进度", 2);
    private readonly Option staff = Boost("员工能力成长", 2);
    private readonly Option staffWalk = Boost("员工移速", 3, 5);
    private readonly Option customerWalk = Boost("顾客移速", 2, 5);
    private readonly Option gear = Boost("游戏速率", 1, 5);

    public override Group Normal { get; }
    public override Group[] Groups { get; }
    private static Gameplay? active;
    private static Gameplay? Live => active is { Ready: true } g ? g : null;
    private readonly Harmony hooks;
    private readonly Action<string> warn;
    private bool installed, failed, prepared;
    private IntPtr owner, form, save;
    private int slot;

    private const long WalletLimit = 999_999_999_999L;
    private const int InventoryLimit = 999_999;

    public Gameplay(Harmony hooks, Action<string> warn)
    {
        this.hooks = hooks;
        this.warn = warn;
        Normal = new("", money, points, items, quality, popularity, sales, staff, staffWalk, customerWalk)
            { ShowZoom = true };
        Groups =
        [
            new("资金与经营", keepMoney, money, setMoney, keepPoint, points, setPoints,
                freeBuild, freeInvest, freeUpkeep),
            new("道具与制作", freeItems, keepItems, items, freeMake),
            new("服装经营", keepClothes, quality, popularity, sales),
            new("员工与顾客", staff, staffWalk, customerWalk),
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

    public override void Refresh()
    {
        try
        {
            var app = BaseScreen() == nameof(GameForm) ? AppData.GetInstance() : null;
            var balances = app?.save_?.lngs;
            int moneyIndex = SaveData.SAVEL_MONEY, pointIndex = SaveData.SAVEL_POINT;
            if (app?.frmGame_ == null || app.map_ == null || balances == null ||
                moneyIndex < 0 || moneyIndex >= balances.Length || balances[moneyIndex] == null ||
                pointIndex < 0 || pointIndex >= balances.Length || balances[pointIndex] == null)
            {
                if (Ready) Leave();
                Status = "进入商场经营画面后可用";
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
            Balance = balances[moneyIndex].Value;
            Status = $"金钱   {Balance:N0}    点数   {balances[pointIndex].Value:N0}";
            Ready = true;
            failed = false;
        }
        catch (Exception ex)
        {
            if (Ready) Leave();
            Status = "暂时无法读取商场数据";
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
        g.owner = IntPtr.Zero;
    }

    private bool Owns(AppData? app) => app != null && app.Pointer == owner &&
        app.save_?.Pointer == save && app.frmGame_?.Pointer == form && AppData.currentSaveSlot_ == slot;

    private void Install()
    {
        Bind(typeof(SaveManager), nameof(SaveManager.OnLoadGame), nameof(Leave), false, Items.ToArray());
        Bind(typeof(SaveManager), nameof(SaveManager.OnNewGame), nameof(Leave), false, Items.ToArray());
        Bind(typeof(TitleForm), nameof(TitleForm.Init), nameof(Leave), false, []);
        Bind(typeof(kairo.unity.form.FormManagerBase), "GetTargetFps", nameof(FrameRate), true, [gear]);

        Bind(typeof(AppData), nameof(AppData.AddMoney), nameof(AddMoney), false, [money, keepMoney]);
        Bind(typeof(AppData), nameof(AppData.SubMoney), nameof(SubMoney), false, [keepMoney]);
        Bind(typeof(AppData), nameof(AppData.AddPoint), nameof(AddPoint), false, [points, keepPoint]);
        Bind(typeof(AppData), nameof(AppData.SubPoint), nameof(SubPoint), false, [keepPoint]);
        Bind(typeof(GameForm), nameof(GameForm.GetBuildPrice), nameof(BuildPrice), true, [freeBuild]);
        Bind(typeof(InvestData), nameof(InvestData.GetPointCost), nameof(InvestCost), true, [freeInvest]);
        Bind(typeof(AppData), nameof(AppData.GetTotalUpkeep), nameof(Upkeep), true, [freeUpkeep]);
        Bind(typeof(ItemData), nameof(ItemData.GetPrice), nameof(ItemPrice), true, [freeItems]);
        Bind(typeof(ItemData), nameof(ItemData.AddStock), nameof(AddItem), false, [items]);
        Bind(typeof(ItemData), nameof(ItemData.SubStock), nameof(SubItem), false, [keepItems]);
        Bind(typeof(ClothesData), nameof(ClothesData.AutoMakeCost), nameof(MakeCost), true, [freeMake]);
        Bind(typeof(ClothesData), nameof(ClothesData.SubStock), nameof(SubClothes), false, [keepClothes]);
        Bind(typeof(ClothesData), nameof(ClothesData.AddQuality), nameof(AddQuality), false, [quality]);
        Bind(typeof(ClothesData), nameof(ClothesData.AddPopular), nameof(AddPopularity), false, [popularity]);
        Bind(typeof(ClothesData), nameof(ClothesData.AddSell), nameof(AddSales), false, [sales]);
        Bind(typeof(Character), nameof(Character.AddStatus), nameof(AddStatus), false, [staff]);
        Bind(typeof(Human), nameof(Human.GetMoveSpeed), nameof(Walk), true, [staffWalk, customerWalk]);
    }

    private static long Read(AppData app, int index) => app.save_?.lngs is { } values &&
        index >= 0 && index < values.Length && values[index] != null ? values[index].Value : 0;

    public override long Current(Option option) => Ready && AppData.GetInstance() is { } app && Owns(app)
        ? Read(app, option == setPoints ? SaveData.SAVEL_POINT : SaveData.SAVEL_MONEY) : 0;

    public override long Maximum(Option option) => WalletLimit;
    public override string Preview(Option action) => "";

    public override string Execute(Option action, long? amount)
    {
        if (!Cheats || !Ready || !action.Available || BaseScreen() != nameof(GameForm) ||
            AppData.GetInstance() is not { } app || !Owns(app) || app.save_?.lngs is not { } balances)
            return "当前经营会话不可用";
        if (action != setMoney && action != setPoints) return "当前操作不可用";
        if (amount is not long value || value < 0 || value > WalletLimit) return "金额超出上限";
        int index = action == setPoints ? SaveData.SAVEL_POINT : SaveData.SAVEL_MONEY;
        if (index < 0 || index >= balances.Length || balances[index] == null) return "余额数据不可用";
        balances[index].Value = value;
        if (action == setMoney) Balance = value;
        return $"当前{action.Label[2..]}   {value:N0}";
    }
}
