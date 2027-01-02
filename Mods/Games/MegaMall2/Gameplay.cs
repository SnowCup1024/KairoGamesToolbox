using data;
using form;
using game;
using HarmonyLib;
using main;
using static KairoMods.ControlKind;

namespace KairoMods;

internal static class GameInfo
{
    public const string Id = "snowcup.kairomods.megamall2";
    public const string Process = "KairoGames.exe";
    public const string Title = "百货商场物语2";
    public const int Height = 920;
}

internal sealed partial class Gameplay : Controls
{
    private static Option Boost(string label, int normal = 1, int max = 100) =>
        new(label, $"正向增量倍率，可输入 1 至 {max} 倍", Factor, max) { NormalMax = normal };
    private static Option Toggle(string label, string hint) => new(label, hint, Switch);
    private readonly Option money = Boost("金钱收入", 2);
    private readonly Option heart = Boost("爱心获得", 2);
    private readonly Option points = Boost("百货点获得", 2);
    private readonly Option walk = Boost("人物移速", 3, 5);
    private readonly Option slot = Boost("店铺服务解锁进度", 2);
    private readonly Option keepMoney = Toggle("金钱不减", "支出时保留余额，仍需满足原有交易条件");
    private readonly Option keepHeart = Toggle("爱心不减", "消费爱心时保留余额");
    private readonly Option keepPoints = Toggle("百货点不减", "消费百货点时保留余额");
    private readonly Option setMoney = new("设置金钱", "输入新的资金余额", Amount);
    private readonly Option setHeart = new("设置爱心", "输入新的爱心余额", Amount);
    private readonly Option setPoints = new("设置百货点", "输入新的点数余额", Amount);
    private readonly Option freeBuild = Toggle("店铺建造免费", "免除店铺建造费用，保留原有条件");
    private readonly Option freeRoad = Toggle("道路建造免费", "免除道路建造费用，保留原有条件");
    private readonly Option freeMaintenance = Toggle("设施维护免费", "免除设施维护费用");
    private readonly Option stock = Boost("店铺库存容量", 1, 20);
    private readonly Option gear = Boost("游戏速率", 1, 5);
    public override Group Normal { get; }
    public override Group[] Groups { get; }
    private static Gameplay? active;
    private static Gameplay? Live => active is { Ready: true } g ? g : null;
    private readonly Harmony hooks;
    private readonly Action<string> warn;
    private bool installed, failed, prepared;
    private IntPtr owner, form, save;
    private int saveSlot = -1;
    private const long MoneyLimit = 999_999_999_999L;
    private const int PointLimit = 999_999_999;

    public Gameplay(Harmony hooks, Action<string> warn)
    {
        this.hooks = hooks; this.warn = warn;
        Normal = new("", money, heart, points, slot, walk) { ShowZoom = true };
        Groups = [new("资金与资源", keepMoney, money, setMoney, keepHeart, heart, setHeart,
            keepPoints, points, setPoints), new("商场经营", freeBuild, freeRoad, freeMaintenance, stock, slot),
            new("人物与速率", walk, gear) { ShowZoom = true }];
        SetCheats(false);
    }

    public override void Prepare()
    {
        if (prepared || BaseScreen(nameof(SelectForm)) == null) return;
        try
        {
            var values = AppData.GetInstance()?.sysSave_?.ints;
            int index = (int)AppData.SYSSAVEI.OPEN_HIGHSPEED;
            if (values == null || index < 0 || index >= values.Length || values[index] == null) return;
            if (values[index].Get() == 0) values[index].Set(1);
            prepared = true;
        }
        catch (Exception ex)
        {
            prepared = true;
            warn($"原生游戏速率选项不可用：{ex}");
        }
    }

    private void Bind(Type type, string method, string patch, bool after, Option[] affected, Type[] arguments)
    {
        try
        {
            var target = AccessTools.Method(type, method, arguments) ?? throw new MissingMethodException(type.FullName, method);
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
            var app = BaseScreen(nameof(SelectForm)) == nameof(SelectForm) ? AppData.GetInstance() : null;
            if (app?.frmSelect_ == null || app.save_ == null || PlayerData.GetInstance() == null)
            {
                if (Ready) Leave();
                Status = "进入商场经营画面后可用";
                return;
            }
            if (!installed) { active = this; Install(); installed = true; }
            int currentSlot = AppData.currentSaveSlot_;
            if (owner != app.Pointer || form != app.frmSelect_.Pointer || save != app.save_.Pointer || saveSlot != currentSlot)
            {
                Reset(); Session++;
                (owner, form, save, saveSlot) = (app.Pointer, app.frmSelect_.Pointer, app.save_.Pointer, currentSlot);
            }
            Balance = app.GetMoney(); Limit = MoneyLimit;
            Status = $"金钱 {Balance:N0}";
            Ready = true; failed = false;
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
        g.Ready = false; g.Session++; g.Reset();
        (g.owner, g.form, g.save, g.saveSlot) = (IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, -1);
    }
    private bool Owns(AppData? app) => app != null && app.Pointer == owner && app.save_?.Pointer == save &&
        app.frmSelect_?.Pointer == form && AppData.currentSaveSlot_ == saveSlot;
    private bool Owns(TenantData? tenant) => tenant != null && Owns(tenant.apdat_) &&
        tenant.p_data?.Pointer == PlayerData.GetInstance()?.Pointer && IsPlayerTenant(tenant);
    private static bool IsPlayerTenant(TenantData tenant)
    {
        var list = PlayerData.GetInstance()?.tenantData_v;
        if (list == null) return false;
        for (int i = 0; i < list.Size(); i++)
            if (list.Get(i)?.Pointer == tenant.Pointer) return true;
        return false;
    }
    private void Install()
    {
        var all = Items.ToArray();
        Bind(typeof(AppData), nameof(AppData.LoadGame), nameof(Leave), false, all, [typeof(int)]);
        Bind(typeof(AppData), nameof(AppData.LoadGame), nameof(Leave), false, all, [typeof(int), typeof(bool)]);
        Bind(typeof(AppData), nameof(AppData.NewGame), nameof(Leave), false, all, [typeof(int), typeof(string), typeof(int)]);
        Bind(typeof(TitleForm), nameof(TitleForm.Init), nameof(Leave), false, all, Type.EmptyTypes);
        Bind(typeof(AppData), nameof(AppData.AddMoney), nameof(AddMoney), false, [money, keepMoney], [typeof(int)]);
        Bind(typeof(AppData), nameof(AppData.SubMoney), nameof(SubMoney), false, [keepMoney], [typeof(int)]);
        Bind(typeof(AppData), nameof(AppData.AddHeart), nameof(AddHeart), false, [heart, keepHeart], [typeof(int)]);
        Bind(typeof(AppData), nameof(AppData.SubHeart), nameof(SubHeart), false, [keepHeart], [typeof(int)]);
        Bind(typeof(AppData), nameof(AppData.AddDPoint), nameof(AddPoints), false, [points, keepPoints], [typeof(int)]);
        Bind(typeof(AppData), nameof(AppData.SubDPoint), nameof(SubPoints), false, [keepPoints], [typeof(int)]);
        Bind(typeof(SelectForm), nameof(SelectForm.GetTenantCost), nameof(BuildCost), true, [freeBuild], [typeof(ChipModelData), typeof(int)]);
        Bind(typeof(SelectForm), nameof(SelectForm.GetBuildRoadCost), nameof(RoadCost), true, [freeRoad], [typeof(ChipModelData), typeof(int), typeof(int), typeof(int), typeof(int)]);
        Bind(typeof(SelectForm), nameof(SelectForm.GetMaintenanceCost), nameof(Maintenance), true, [freeMaintenance], [typeof(int), typeof(int)]);
        Bind(typeof(TenantData), nameof(TenantData.GetStock_max), nameof(Stock), true, [stock], Type.EmptyTypes);
        Bind(typeof(TenantData), nameof(TenantData.UpPoint_slotRelease), nameof(SlotProgress), false, [slot], [typeof(int)]);
        Bind(typeof(Character), nameof(Character.GetHumanSpeed), nameof(Walk), true, [walk], [typeof(int), typeof(int)]);
        Bind(typeof(kairo.unity.form.FormManagerBase), "GetTargetFps", nameof(FrameRate), true, [gear], Type.EmptyTypes);
    }
    public override long Current(Option option)
    {
        if (!Ready || AppData.GetInstance() is not { } app || !Owns(app)) return 0;
        return option == setMoney ? app.GetMoney() : option == setHeart ? app.GetHeart() : option == setPoints ? app.GetDPoint() : 0;
    }
    public override long Maximum(Option option) => option == setMoney ? MoneyLimit : PointLimit;
    public override string Preview(Option action) => "";
    public override string Execute(Option action, long? amount)
    {
        if (!Cheats || !Ready || !action.Available || BaseScreen(nameof(SelectForm)) != nameof(SelectForm) ||
            AppData.GetInstance() is not { } app || !Owns(app) || app.save_ is not { } data) return "当前商场会话不可用";
        if (amount is not long value || value < 0 || value > Maximum(action)) return "数值超出可输入范围";
        if (action == setMoney) data.SetLong(AppData.SAVEL.MONEY, value);
        else if (action == setHeart) data.SetInt(AppData.SAVEI.HEART, (int)value);
        else if (action == setPoints) data.SetInt(AppData.SAVEI.DPOINT, (int)value);
        else return "当前操作不可用";
        Balance = app.GetMoney();
        return $"当前{action.Label[2..]}   {Current(action):N0}";
    }
}
