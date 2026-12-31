using data;
using form;
using game;
using HarmonyLib;
using kairo.framework.savedata;
using map;
using main;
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
    private readonly Option pointGain = Boost("町点获得", 2);
    private readonly Option itemGain = Boost("道具获得", 1);
    private readonly Option satisfaction = Boost("居民满意度", 2);
    private readonly Option move = Boost("居民移速", 3, 5);
    private readonly Option gear = Boost("游戏速率", 1, 5);

    private readonly Option keepMoney = Toggle("金钱不减", "支付时保留余额，仍需满足原有购买条件");
    private readonly Option keepPoints = Toggle("町点不减", "支付时保留余额，仍需满足原有条件");
    private readonly Option setMoney = new("设置金钱", "输入新的金钱余额", Amount);
    private readonly Option setPoints = new("设置町点", "输入新的町点余额", Amount);
    private readonly Option freeBuild = Toggle("免费建造", "免除设施建造金钱费用");
    private readonly Option freeUpgrade = Toggle("免费设施升级", "免除设施与城守府升级费用");
    private readonly Option freeDevelop = Toggle("免费开拓", "免除土地开拓费用");
    private readonly Option freeInvest = Toggle("免费投资", "免除任务投资费用");
    private readonly Option freeItems = Toggle("免费购买道具", "免除道具购买费用");
    private readonly Option freeUpkeep = Toggle("免设施维护费", "免除全城设施维护费");
    private readonly Option keepItems = Toggle("道具不减", "使用道具后保留原有库存");
    private readonly Option keepStamina = Toggle("战斗体力不减", "战斗单位使用体力后保留现有体力");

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
        Normal = new("", moneyGain, pointGain, satisfaction, move) { ShowZoom = true };
        Groups =
        [
            new("资金与城镇", keepMoney, moneyGain, setMoney, keepPoints, pointGain, setPoints,
                freeBuild, freeDevelop, freeUpkeep),
            new("设施与道具", freeUpgrade, freeInvest, freeItems, keepItems, itemGain),
            new("居民与战斗", satisfaction, move, keepStamina),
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
            int index = SaveData.SAVEL_MONEY;
            if (app?.frmGame_ == null || app.map_ == null || app.save_ == null || balances == null ||
                index < 0 || index >= balances.Length)
            {
                if (Ready) Leave();
                Status = "进入平安京经营画面后可用";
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

            Balance = balances[index];
            Limit = BalanceLimit;
            long points = SaveData.SAVEL_POINT >= 0 && SaveData.SAVEL_POINT < balances.Length
                ? balances[SaveData.SAVEL_POINT] : 0;
            Status = $"金钱 {Balance:N0}  ·  町点 {points:N0}";
            Ready = true;
            failed = false;
        }
        catch (Exception ex)
        {
            if (Ready) Leave();
            Status = "暂时无法读取城镇数据";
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
        app.save_?.Pointer == save && AppData.currentSaveSlot_ == slot;

    private void Install()
    {
        Bind(typeof(KfSaveManager), nameof(KfSaveManager.LoadGame), nameof(Leave), false, []);
        Bind(typeof(KfSaveManager), nameof(KfSaveManager.NewGame), nameof(Leave), false, []);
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
        Bind(typeof(AppData), nameof(AppData.GetDevelopCost), nameof(DevelopCost), true,
            [freeDevelop], [typeof(GameMap.Area)]);
        Bind(typeof(Building), nameof(Building.GetUpgradeCost), nameof(UpgradeCost), true,
            [freeUpgrade]);
        Bind(typeof(Town), nameof(Town.GetTownHallLevelUpCost), nameof(UpgradeCost), true,
            [freeUpgrade]);
        Bind(typeof(Town), nameof(Town.GetTownHallLevelUpDevelop), nameof(DevelopCost), true,
            [freeUpgrade]);
        Bind(typeof(QuestData), nameof(QuestData.GetCost), nameof(InvestCost), true,
            [freeInvest]);
        Bind(typeof(ItemData), nameof(ItemData.GetPurchaseCost), nameof(ItemCost), true,
            [freeItems]);
        Bind(typeof(AppData), nameof(AppData.GetTotalUpkeep), nameof(Upkeep), true,
            [freeUpkeep]);

        Bind(typeof(ItemData), nameof(ItemData.AddStock), nameof(AddItem), false,
            [itemGain], [typeof(int), typeof(bool)]);
        Bind(typeof(ItemData), nameof(ItemData.SubStock), nameof(SubItem), false,
            [keepItems], [typeof(int)]);
        Bind(typeof(Character), nameof(Character.AddSatisfaction), nameof(Satisfaction), false,
            [satisfaction], [typeof(int)]);
        Bind(typeof(Human), nameof(Human.GetMoveSpeed), nameof(Walk), true, [move]);
        Bind(typeof(Human), nameof(Human.SubStamina), nameof(SpendStamina), false, [keepStamina],
            [typeof(int)]);
        Bind(typeof(kairo.unity.form.FormManagerBase), "GetTargetFps", nameof(FrameRate), true, [gear]);
    }
}
