using data;
using form;
using game;
using HarmonyLib;
using main;
using static KairoMods.ControlKind;

namespace KairoMods;

internal sealed partial class Gameplay : Controls
{
    private static Option Boost(string name, int normal = 1, int max = 100) =>
        new(name, $"{name} · 输入 1 至 {max} 倍", Factor, max) { NormalMax = normal };
    private static Option Toggle(string name, string hint) => new(name, hint, Switch);

    private readonly Option keepMoney = Toggle("金钱不减", "保留余额，仍需满足原有购买条件");
    private readonly Option income = Boost("金钱收入", 2);
    private readonly Option setMoney = new("设置金钱", "输入新的资金余额", Amount);
    private readonly Option freeBuild = Toggle("免费建造", "免除设施与道路建造扣款，保留原有建造条件");
    private readonly Option freeInvest = Toggle("免费投资", "免除投资项目的金钱扣款");
    private readonly Option freeUpkeep = Toggle("免设施维护费", "免除旅馆设施的维护费用");
    private readonly Option freeItems = Toggle("免费道具", "免除商店道具的购买费用");
    private readonly Option keepItems = Toggle("道具不减", "使用普通已发现道具时保留持有数量");
    private readonly Option items = Boost("道具获得");
    private readonly Option fillItems = new("补充已有道具", "仅补充已发现、持有且可重复使用的道具", ControlKind.Action);
    private readonly Option fastBuild = Toggle("快速建造", "已有建筑施工在下一次设施更新时正常完成");
    private readonly Option satisfaction = Boost("顾客满意度", 2);
    private readonly Option estimation = Boost("顾客评价成长", 2);
    private readonly Option guide = Boost("指南评分", 2);
    private readonly Option worker = Boost("员工移速", 3, 5);
    private readonly Option customer = Boost("顾客移速", 2, 5);
    private readonly Option gear = Boost("游戏速率", 1, 5);

    public override Group Normal { get; }
    public override Group[] Groups { get; }
    private static Gameplay? active;
    private readonly Harmony hooks;
    private readonly Action<string> warn;
    private bool installed, failed, prepared;
    private IntPtr owner, form, save;
    private int slot;
    private static Gameplay? Live => active is { Ready: true } g ? g : null;

    // The game keeps its balance in a signed 64-bit number without an engine cap.
    // Limit direct entry to twelve digits to avoid unbounded UI and accounting values.
    private const long MoneyLimit = 999_999_999_999L;
    private const int ItemLimit = 99;

    public Gameplay(Harmony hooks, Action<string> warn)
    {
        this.hooks = hooks;
        this.warn = warn;
        Normal = new("", income, satisfaction, estimation, guide, worker, customer) { ShowZoom = true };
        Groups =
        [
            new("资金与投资", keepMoney, income, setMoney, freeBuild, freeInvest, freeUpkeep),
            new("设施与道具", fastBuild, freeItems, keepItems, items, fillItems),
            new("顾客与经营", satisfaction, estimation, guide, worker, customer),
            new("速率与缩放", gear) { ShowZoom = true }
        ];
        SetCheats(false);
    }

    public override void Prepare()
    {
        if (prepared || BaseScreen() == null) return;
        try
        {
            var sys = AppData.GetInstance()?.sysSave_?.ints;
            int index = AppData.SYSSAVEI_OPEN_HIGHSPEED;
            if (sys == null || index < 0 || index >= sys.Length) return;
            // Enable the game's own fast mode selection without changing the selected speed.
            if (sys[index] == 0) sys[index] = 1;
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
            var balance = app?.save_?.lngs;
            int index = app != null ? AppData.SAVEL_MONEY : -1;
            if (app?.frmGame_ == null || app.map_ == null || balance == null ||
                index < 0 || index >= balance.Length)
            {
                if (Ready) Leave();
                Status = "进入旅馆经营画面后可用";
                return;
            }
            if (!installed)
            {
                active = this;
                Install();
                installed = true;
            }
            if (owner != app.Pointer || form != app.frmGame_.Pointer ||
                save != app.save_.Pointer || slot != AppData.currentSaveSlot_)
            {
                Reset();
                Session++;
                (owner, form, save, slot) = (app.Pointer, app.frmGame_.Pointer,
                    app.save_.Pointer, AppData.currentSaveSlot_);
            }
            Balance = balance[index];
            Limit = MoneyLimit;
            Status = $"金钱   {Balance:N0}";
            Ready = true;
            failed = false;
        }
        catch (Exception ex)
        {
            if (Ready) Leave();
            Status = "暂时无法读取经营数据";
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
        app.save_?.Pointer == save;

    private void Bind(Type type, string method, string patch, bool after,
        Option[] affected, Type[]? arguments = null)
    {
        try
        {
            var original = AccessTools.Method(type, method, arguments);
            var handler = new HarmonyMethod(typeof(Gameplay), patch);
            hooks.Patch(original, prefix: after ? null : handler, postfix: after ? handler : null);
        }
        catch (Exception ex)
        {
            foreach (var option in affected) option.Available = false;
            warn($"{type.Name}.{method} 无法启用：{ex}");
        }
    }

    private void Install()
    {
        Bind(typeof(AppData), "LoadGame", nameof(Leave), false, Items.ToArray(), [typeof(int), typeof(bool)]);
        Bind(typeof(AppData), "LoadGame", nameof(Leave), false, Items.ToArray(), [typeof(int)]);
        Bind(typeof(AppData), "NewGame", nameof(Leave), false, Items.ToArray());
        Bind(typeof(TitleForm), "Init", nameof(Leave), false, []);
        Bind(typeof(AppData), "AddMoney", nameof(AddMoney), false, [income, keepMoney]);
        Bind(typeof(AppData), "SubMoney", nameof(SubMoney), false, [keepMoney, freeBuild, freeInvest]);
        Bind(typeof(ItemData), "GetPurchaseCost", nameof(ItemCost), true, [freeItems]);
        Bind(typeof(ItemData), "GetPurchaseCost2", nameof(ItemCost), true, [freeItems]);
        Bind(typeof(AppData), "GetTotalUpkeep", nameof(Upkeep), true, [freeUpkeep]);
        Bind(typeof(Building), "Update", nameof(Build), false, [fastBuild]);
        Bind(typeof(Human), "GetSatisfaction", nameof(Satisfaction), true, [satisfaction]);
        Bind(typeof(Human), "AddSatisfaction", nameof(Estimation), false, [estimation]);
        Bind(typeof(GuideBookData), "VotePoints", nameof(Guide), false, [guide]);
        Bind(typeof(Human), "GetMoveSpeed", nameof(Walk), true, [worker, customer]);
        Bind(typeof(kairo.unity.form.FormManagerBase), "GetTargetFps", nameof(FrameRate), true, [gear]);

        Scope(typeof(GameForm), "_update", nameof(BeginBuild), nameof(EndBuild), freeBuild);
        Scope(typeof(AppData), "StartInvest", nameof(BeginInvest), nameof(EndInvest), freeInvest);
        Scope(typeof(GameForm), "ProgressTime", nameof(BeginProgress), nameof(EndProgress), freeBuild);
        InventoryScopes();
    }

    private void Scope(Type type, string name, string before, string after, Option option)
    {
        try
        {
            hooks.Patch(AccessTools.Method(type, name),
                prefix: new HarmonyMethod(typeof(Gameplay), before),
                finalizer: new HarmonyMethod(typeof(Gameplay), after));
        }
        catch (Exception ex)
        {
            option.Available = false;
            warn($"{type.Name}.{name} 无法启用：{ex}");
        }
    }
}

