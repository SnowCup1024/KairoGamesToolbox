using form;
using game;
using HarmonyLib;
using main;
using static KairoMods.ControlKind;
using GameForm = form.GameForm;

namespace KairoMods;

internal sealed partial class Gameplay : Controls
{
    private static Option Boost(string label, int normal = 1, int max = 100) =>
        new(label, $"可输入 1 至 {max} 倍", Factor, max) { NormalMax = normal };
    private static Option Toggle(string label, string hint) => new(label, hint, Switch);
    private readonly Option income = Boost("金钱获得倍率", 2);
    private readonly Option keepMoney = Toggle("金钱不减", "消费时保留金钱，原交易条件仍需满足");
    private readonly Option setMoney = new("设置金钱", "输入新的金钱余额", Amount);
    private readonly Option burgerGain = Boost("汉堡点获得倍率", 2);
    private readonly Option heartGain = Boost("爱心点获得倍率", 2);
    private readonly Option recycleGain = Boost("回收点获得倍率", 2);
    private readonly Option keepBurger = Toggle("汉堡点不减", "消耗汉堡点时保留余额");
    private readonly Option keepHeart = Toggle("爱心点不减", "消耗爱心点时保留余额");
    private readonly Option keepRecycle = Toggle("回收点不减", "消耗回收点时保留余额");
    private readonly Option setBurger = new("设置汉堡点", "输入新的汉堡点余额", Amount);
    private readonly Option setHeart = new("设置爱心点", "输入新的爱心点余额", Amount);
    private readonly Option setRecycle = new("设置回收点", "输入新的回收点余额", Amount);
    private readonly Option staffSpeed = Boost("员工移动速度", 3, 5);
    private readonly Option staffExp = Boost("员工经验倍率", 2);
    private readonly Option cooking = Boost("烹饪速度", 1, 10);
    private readonly Option develop = Boost("菜品研发速度", 1, 10);
    private readonly Option keepStamina = Toggle("员工体力不减", "在职员工消耗体力时保留当前体力");
    private readonly Option charm = Boost("菜品魅力增长", 1);
    private readonly Option freeLabor = Toggle("免除店铺工资", "店铺工资计算为零");
    private readonly Option gear = Boost("游戏速率", 1, 5);

    public override Group Normal { get; }
    public override Group[] Groups { get; }
    private static Gameplay? active;
    private static Gameplay? Live => active is { Ready: true } g ? g : null;
    private readonly Harmony hooks;
    private readonly Action<string> warn;
    private bool installed, failed, prepared;
    private IntPtr owner, form, save;
    private int slot = -1;
    private readonly HashSet<IntPtr> staffPointers = new(), statusPointers = new();
    private long nextStaffRefresh;

    public Gameplay(Harmony hooks, Action<string> warn)
    {
        this.hooks = hooks; this.warn = warn;
        Normal = new("", income, burgerGain, heartGain, recycleGain, staffSpeed, staffExp) { ShowZoom = true };
        Groups = [new("资金", keepMoney, income, setMoney),
            new("经营点数", keepBurger, burgerGain, setBurger, keepHeart, heartGain, setHeart),
            new("回收点", keepRecycle, recycleGain, setRecycle),
            new("员工与菜品", staffSpeed, staffExp, keepStamina, cooking, develop, charm, freeLabor),
            new("速率与缩放", gear) { ShowZoom = true }];
        SetCheats(false);
    }
    public override void Prepare()
    {
        if (prepared || BaseScreen() == null) return;
        try
        {
            var values = AppData.GetInstance()?.sysSave_?.ints;
            int index = AppData.SYSSAVEI_FAST_MODE_UNLOCK;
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
    private void Bind(Type type, string method, string patch, bool after, Option[] affected, Type[] args)
    {
        try
        {
            var target = AccessTools.Method(type, method, args) ?? throw new MissingMethodException(type.FullName, method);
            var handler = new HarmonyMethod(typeof(Gameplay), patch);
            hooks.Patch(target, prefix: after ? null : handler, postfix: after ? handler : null);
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
        g.Ready = false; g.Session++; g.Reset();
        (g.owner, g.form, g.save, g.slot) = (IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, -1);
        g.staffPointers.Clear(); g.statusPointers.Clear(); g.nextStaffRefresh = 0;
    }
    public override void Refresh()
    {
        try
        {
            var app = BaseScreen() == nameof(GameForm) ? AppData.GetInstance() : null;
            if (app?.frmGame_ == null || app.save_ == null || app.save_.Pointer == IntPtr.Zero || app.save_.ints == null || app.save_.lngs == null)
            {
                if (Ready) Leave();
                Status = "进入汉堡店经营画面后可用"; return;
            }
            if (!installed) { active = this; Install(); installed = true; }
            int currentSlot = AppData.currentSaveSlot_;
            if (owner != app.Pointer || form != app.frmGame_.Pointer || save != app.save_.Pointer || slot != currentSlot)
            {
                Reset(); Session++;
                (owner, form, save, slot) = (app.Pointer, app.frmGame_.Pointer, app.save_.Pointer, currentSlot);
                staffPointers.Clear(); statusPointers.Clear(); nextStaffRefresh = 0;
            }
            RefreshStaff(app);
            Balance = app.GetMoney(); Limit = Math.Max(Balance, AppData.MONEY_MAX);
            Status = $"金钱 {Balance:N0}";
            Ready = true; failed = false;
        }
        catch (Exception ex)
        {
            if (Ready) Leave(); Status = "暂时无法读取汉堡店数据";
            if (!failed) warn(ex.ToString()); failed = true;
        }
    }
    private bool Owns(AppData? app) => app != null && app.Pointer == owner && app.frmGame_?.Pointer == form &&
        app.save_?.Pointer == save && AppData.currentSaveSlot_ == slot;
    private void RefreshStaff(AppData app)
    {
        if (Environment.TickCount64 < nextStaffRefresh) return;
        nextStaffRefresh = Environment.TickCount64 + 1000;
        staffPointers.Clear(); statusPointers.Clear();
        var maps = app.map_;
        if (maps == null) return;
        for (int i = 0; i < maps.Count; i++)
        {
            var list = maps[i]?.staff_;
            for (int j = 0; list != null && j < list.Count; j++)
                Remember(list[j]);
        }
        var tables = app.laboMap_?.kitchenTable_;
        for (int i = 0; tables != null && i < tables.Count; i++)
            Remember(tables[i]?.staff_);
        void Remember(Staff? staff)
        {
            if (staff == null || staff.Pointer == IntPtr.Zero) return;
            staffPointers.Add(staff.Pointer);
            if (staff.status_ is { } status && status.Pointer != IntPtr.Zero) statusPointers.Add(status.Pointer);
        }
    }
    private bool Owns(Staff? staff, AppData app) => Owns(app) && staff != null && staffPointers.Contains(staff.Pointer);
    private bool OwnsStatus(game.Status.Staff? status, AppData app) => Owns(app) && status != null && statusPointers.Contains(status.Pointer);
    private bool Owns(Shop? shop, AppData app)
    {
        if (!Owns(app) || shop == null || app.map_ is not { } maps) return false;
        for (int i = 0; i < maps.Count; i++) if (maps[i]?.shop_?.Pointer == shop.Pointer) return true;
        return false;
    }
    private bool Owns(Recipe? recipe, AppData app)
    {
        if (!Owns(app) || recipe == null || app.recipeList_ is not { } recipes) return false;
        for (int i = 0; i < recipes.Count; i++) if (recipes[i]?.Pointer == recipe.Pointer) return true;
        return false;
    }
    private void Install()
    {
        Bind(typeof(AppData), nameof(AppData.LoadGame), nameof(Leave), false, Items.ToArray(), [typeof(int), typeof(Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<byte>)]);
        Bind(typeof(AppData), nameof(AppData.NewGame), nameof(Leave), false, Items.ToArray(), [typeof(int), typeof(bool)]);
        Bind(typeof(TitleForm), nameof(TitleForm.Init), nameof(Leave), false, Items.ToArray(), []);
        Bind(typeof(AppData), nameof(AppData.AddMoney), nameof(AddMoney), false, [income, keepMoney], [typeof(long)]);
        Bind(typeof(AppData), nameof(AppData.AddPtsBurger), nameof(AddBurger), false, [burgerGain, keepBurger], [typeof(int)]);
        Bind(typeof(AppData), nameof(AppData.AddPtsHeart), nameof(AddHeart), false, [heartGain, keepHeart], [typeof(int)]);
        Bind(typeof(AppData), nameof(AppData.AddRecyclePts), nameof(AddRecycle), false, [recycleGain, keepRecycle], [typeof(int)]);
        Bind(typeof(Staff), nameof(Staff.GetSpeed), nameof(StaffSpeed), true, [staffSpeed], []);
        Bind(typeof(Staff), nameof(Staff.AddExp), nameof(StaffExp), false, [staffExp], [typeof(int)]);
        Bind(typeof(Staff), nameof(Staff.GetCookingTime), nameof(CookingTime), true, [cooking], [typeof(Recipe)]);
        Bind(typeof(Staff), nameof(Staff.GetDevelopSpeed), nameof(DevelopSpeed), true, [develop], []);
        Bind(typeof(game.Status.Staff), nameof(game.Status.Staff.AddStamina), nameof(AddStamina), false, [keepStamina], [typeof(float)]);
        Bind(typeof(Recipe), nameof(Recipe.AddCharm), nameof(AddCharm), false, [charm], [typeof(int)]);
        Bind(typeof(Shop), nameof(Shop.GetLaborCost), nameof(LaborCost), true, [freeLabor], []);
        Bind(typeof(kairo.unity.form.FormManagerBase), "GetTargetFps", nameof(FrameRate), true, [gear], []);
    }
    private static long Gain(long delta, long current, long max, Option option)
    {
        if (delta <= 0 || !option.Enabled || current < 0 || current >= max) return delta;
        long room = max - current;
        return delta > room / option.Value ? room : delta * option.Value;
    }
    private static int Point(int delta, int current, int max, Option gain, Option keep) =>
        delta < 0 && keep.Enabled ? 0 : (int)Gain(delta, current, max, gain);
    private static int Scale(int value, Option option) => value > 0 && option.Enabled ?
        (int)Math.Min(int.MaxValue / 2L, (long)value * option.Value) : value;
    private static void AddMoney(AppData __instance, ref long __0)
    {
        if (Live is not { } g || !g.Owns(__instance)) return;
        __0 = __0 < 0 && g.keepMoney.Enabled ? 0 : Gain(__0, __instance.GetMoney(), AppData.MONEY_MAX, g.income);
    }
    private static void AddBurger(AppData __instance, ref int __0)
    { if (Live is { } g && g.Owns(__instance)) __0 = Point(__0, __instance.GetPtsBurger(), AppData.PTS_BURGER_MAX, g.burgerGain, g.keepBurger); }
    private static void AddHeart(AppData __instance, ref int __0)
    { if (Live is { } g && g.Owns(__instance)) __0 = Point(__0, __instance.GetPtsHeart(), AppData.PTS_HEART_MAX, g.heartGain, g.keepHeart); }
    private static void AddRecycle(AppData __instance, ref int __0)
    { if (Live is { } g && g.Owns(__instance)) __0 = Point(__0, __instance.GetRecyclePts(), AppData.RECYCLE_PTS_MAX, g.recycleGain, g.keepRecycle); }
    private static void StaffSpeed(Staff __instance, ref int __result)
    { if (Live is { } g && AppData.GetInstance() is { } app && g.Owns(__instance, app)) __result = Scale(__result, g.staffSpeed); }
    private static void StaffExp(Staff __instance, ref int __0)
    { if (Live is { } g && AppData.GetInstance() is { } app && g.Owns(__instance, app)) __0 = Scale(__0, g.staffExp); }
    private static void CookingTime(Staff __instance, ref int __result)
    { if (__result > 0 && Live is { } g && g.cooking.Enabled && AppData.GetInstance() is { } app && g.Owns(__instance, app)) __result = Math.Max(1, __result / g.cooking.Value); }
    private static void DevelopSpeed(Staff __instance, ref int __result)
    { if (Live is { } g && AppData.GetInstance() is { } app && g.Owns(__instance, app)) __result = Scale(__result, g.develop); }
    private static void AddStamina(game.Status.Staff __instance, ref float __0)
    { if (__0 < 0 && Live is { } g && g.keepStamina.Enabled && AppData.GetInstance() is { } app && g.OwnsStatus(__instance, app)) __0 = 0; }
    private static void AddCharm(Recipe __instance, ref int __0)
    { if (Live is { } g && AppData.GetInstance() is { } app && g.Owns(__instance, app)) __0 = Scale(__0, g.charm); }
    private static void LaborCost(Shop __instance, ref int __result)
    { if (__result > 0 && Live is { } g && g.freeLabor.Enabled && AppData.GetInstance() is { } app && g.Owns(__instance, app)) __result = 0; }
    private int Index(Option option) => option == setBurger ? AppData.SAVEI_PTS_BURGER : option == setHeart ? AppData.SAVEI_PTS_HEART : AppData.SAVEI_RECYCLE_PTS;
    public override long Current(Option option) => Ready && AppData.GetInstance() is { } app && Owns(app) ?
        option == setMoney ? app.GetMoney() : option == setBurger ? app.GetPtsBurger() : option == setHeart ? app.GetPtsHeart() : option == setRecycle ? app.GetRecyclePts() : 0 : 0;
    public override long Maximum(Option option) => option == setMoney ? Limit : option == setBurger ? AppData.PTS_BURGER_MAX : option == setHeart ? AppData.PTS_HEART_MAX : option == setRecycle ? AppData.RECYCLE_PTS_MAX : 0;
    public override string Preview(Option action) => "";
    public override string Execute(Option action, long? amount)
    {
        if (!Cheats || !Ready || !action.Available || BaseScreen() != nameof(GameForm) || AppData.GetInstance() is not { } app || !Owns(app)) return "当前汉堡店会话不可用";
        if (amount is not long value || value < 0 || value > Maximum(action)) return "数值超出当前上限";
        if (action == setMoney) { app.SetMoney(value); Balance = app.GetMoney(); }
        else if ((action == setBurger || action == setHeart || action == setRecycle) && app.save_?.ints is { } values)
        {
            int index = Index(action);
            if (index < 0 || index >= values.Length) return "点数数据不可用";
            values[index] = (int)value;
        }
        else return "当前操作不可用";
        return $"当前{action.Label[2..]}   {Current(action):N0}";
    }
}



