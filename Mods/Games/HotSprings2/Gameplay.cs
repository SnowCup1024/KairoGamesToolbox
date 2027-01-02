using data;
using form;
using game;
using HarmonyLib;
using kairo.unity.form;
using savedata;
using ui;
using static KairoMods.ControlKind;

namespace KairoMods;

internal sealed partial class Gameplay : Controls
{
    private static Option Boost(string label, int normal = 1, int max = 100) => new(label, $"正向数值倍率，可输入 1 至 {max} 倍", Factor, max) { NormalMax = normal };
    private static Option Toggle(string label, string hint) => new(label, hint, Switch);
    private readonly Option income = Boost("金钱收入倍率", 2), points = Boost("点数获得倍率", 2), worker = Boost("员工移动速度", 3, 5), customer = Boost("顾客移动速度", 2, 5), satisfaction = Boost("顾客满意度倍率", 2, 20), gear = Boost("游戏速率", 1, 5);
    private readonly Option keepMoney = Toggle("金钱不减", "支出时保留余额，原有支付条件仍生效"), keepPoints = Toggle("点数不减", "消费点数时保留余额，原有支付条件仍生效"), upkeep = Toggle("免维护费", "免除设施和员工维护费用"), itemCost = Toggle("免费道具", "免除购买道具的金钱费用"), researchCost = Toggle("免费研究", "免除研究费用");
    private readonly Option setMoney = new("设置金钱", "输入新的金钱余额", Amount), setPoints = new("设置点数", "输入新的点数余额", Amount);
    public override Group Normal { get; }
    public override Group[] Groups { get; }
    private static Gameplay? active;
    private static Gameplay? Live => active is { Ready: true } g ? g : null;
    private readonly Harmony hooks;
    private readonly Action<string> warn;
    private bool installed, failed, prepared;
    private IntPtr owner, form, save;
    private int slot = -1;
    private const long LimitValue = 999_999_999_999L;
    [ThreadStatic] private static int moneyDepth, pointDepth;

    public Gameplay(Harmony hooks, Action<string> warn)
    {
        this.hooks = hooks; this.warn = warn;
        Normal = new("", income, points, worker, customer, satisfaction) { ShowZoom = true };
        Groups = [new("资金与点数", keepMoney, income, setMoney, keepPoints, points, setPoints), new("旅馆经营", upkeep, itemCost, researchCost, satisfaction, worker, customer), new("速率与缩放", gear) { ShowZoom = true }];
        SetCheats(false);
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
        catch (Exception ex) { prepared = true; warn($"原生游戏速率选项不可用：{ex}"); }
    }
    public override void Refresh()
    {
        try
        {
            var app = BaseScreen() == nameof(GameForm) ? AppData.GetInstance() : null;
            var balances = app?.save_?.lngs;
            int mi = SaveData.SAVEL_MONEY, pi = SaveData.SAVEL_POINT;
            if (app?.frmGame_ == null || app.map_ == null || balances == null || mi < 0 || pi < 0 || mi >= balances.Length || pi >= balances.Length)
            { if (Ready) Leave(); Status = "进入旅馆经营画面后可用"; return; }
            if (!installed) { active = this; Install(); installed = true; }
            int currentSlot = AppData.currentSaveSlot_;
            if (owner != app.Pointer || form != app.frmGame_.Pointer || save != app.save_.Pointer || slot != currentSlot)
            { Reset(); Session++; (owner, form, save, slot) = (app.Pointer, app.frmGame_.Pointer, app.save_.Pointer, currentSlot); }
            Balance = balances[mi]; Limit = Math.Max(LimitValue, Balance);
            Status = $"金钱 {Balance:N0}"; Ready = true; failed = false;
        }
        catch (Exception ex) { if (Ready) Leave(); Status = "暂时无法读取经营数据"; if (!failed) warn(ex.ToString()); failed = true; }
    }
    public static void Detach() => active = null;
    private static void Leave()
    {
        if (active is not { } g) return;
        g.Ready = false; g.Session++; g.Reset(); (g.owner, g.form, g.save, g.slot) = (IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, -1);
    }
    private bool Owns(AppData? app) => app != null && app.Pointer == owner && app.frmGame_?.Pointer == form && app.save_?.Pointer == save && AppData.currentSaveSlot_ == slot;
    public override long Current(Option option) => Ready && AppData.GetInstance() is { } app && Owns(app) ? app.save_.lngs[option == setPoints ? SaveData.SAVEL_POINT : SaveData.SAVEL_MONEY] : 0;
    public override long Maximum(Option option) => Math.Max(LimitValue, Current(option));
    public override string Preview(Option action) => "";
    public override string Execute(Option action, long? amount)
    {
        if (!Cheats || !Ready || !action.Available || BaseScreen() != nameof(GameForm) || AppData.GetInstance() is not { } app || !Owns(app)) return "当前旅馆会话不可用";
        if (action != setMoney && action != setPoints) return "当前操作不可用";
        if (amount is not long value || value < 0 || value > Maximum(action)) return "数值超出可输入范围";
        app.save_.lngs[action == setMoney ? SaveData.SAVEL_MONEY : SaveData.SAVEL_POINT] = value;
        if (action == setMoney) Balance = value;
        return $"当前{action.Label[2..]}   {value:N0}";
    }
    private void Bind(Type type, string method, string patch, bool after, Option[] affected, Type[] args, string? finalizer = null)
    {
        try
        {
            var target = AccessTools.Method(type, method, args) ?? throw new MissingMethodException(type.FullName, method);
            var handler = new HarmonyMethod(typeof(Gameplay), patch);
            hooks.Patch(target, prefix: after ? null : handler, postfix: after ? handler : null, finalizer: finalizer == null ? null : new HarmonyMethod(typeof(Gameplay), finalizer));
        }
        catch (Exception ex) { foreach (var option in affected) option.Available = false; warn($"{type.Name}.{method} 无法启用：{ex}"); }
    }
    private void Install()
    {
        Option[] all = Items.ToArray();
        Bind(typeof(SaveManager), nameof(SaveManager.OnLoadGame), nameof(Leave), false, all, Type.EmptyTypes);
        Bind(typeof(SaveManager), nameof(SaveManager.OnNewGame), nameof(Leave), false, all, [typeof(Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<Il2CppSystem.Object>)]);
        Bind(typeof(TitleForm), nameof(TitleForm.Init), nameof(Leave), false, all, Type.EmptyTypes);
        Bind(typeof(AppData), nameof(AppData.AddMoney), nameof(AddMoney), false, [income, keepMoney], [typeof(long), typeof(int)], nameof(MoneyExit));
        Bind(typeof(AppData), nameof(AppData.SubMoney), nameof(SubMoney), false, [income, keepMoney], [typeof(long), typeof(int)], nameof(MoneyExit));
        Bind(typeof(AppData), nameof(AppData.AddPoint), nameof(AddPoint), false, [points, keepPoints], [typeof(long)], nameof(PointExit));
        Bind(typeof(AppData), nameof(AppData.SubPoint), nameof(SubPoint), false, [points, keepPoints], [typeof(long)], nameof(PointExit));
        Bind(typeof(AppData), nameof(AppData.GetTotalUpkeep), nameof(Upkeep), true, [upkeep], [typeof(bool), typeof(bool)]);
        Bind(typeof(ItemData), nameof(ItemData.GetPurchaseCost), nameof(ItemCost), true, [itemCost], Type.EmptyTypes);
        Bind(typeof(ItemData), nameof(ItemData.GetResearchCost), nameof(ResearchCost), true, [researchCost], Type.EmptyTypes);
        Bind(typeof(Human), nameof(Human.GetMoveSpeed), nameof(Walk), true, [worker, customer], Type.EmptyTypes);
        Bind(typeof(Human), nameof(Human.AddSatisfaction), nameof(Satisfaction), false, [satisfaction], [typeof(Character.EvalTypes), typeof(int), typeof(map.Building), typeof(map.Bath)]);
        Bind(typeof(FormManagerBase), "GetTargetFps", nameof(FrameRate), true, [gear], Type.EmptyTypes);
    }
}
