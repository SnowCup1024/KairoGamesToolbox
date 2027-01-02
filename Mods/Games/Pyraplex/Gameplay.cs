using data;
using form;
using game;
using HarmonyLib;
using main;
using static KairoMods.ControlKind;

namespace KairoMods;

internal static class GameInfo
{
    public const string Id = "snowcup.kairomods.pyraplex";
    public const string Process = "KairoGames.exe";
    public const string Title = "金字塔王国物语";
    public const int Height = 920;
}

internal sealed partial class Gameplay : Controls
{
    private static Option Boost(string label, int normal = 1, int max = 100) =>
        new(label, $"只放大正向数值，可输入 1 至 {max} 倍", Factor, max) { NormalMax = normal };
    private static Option Toggle(string label, string hint) => new(label, hint, Switch);

    private readonly Option income = Boost("金钱收入倍率", 2);
    private readonly Option walk = Boost("人物移动速度", 3, 5);
    private readonly Option hearts = Boost("顾客爱心获得", 2);
    private readonly Option skills = Boost("员工技能成长", 2);
    private readonly Option keepMoney = Toggle("金钱不减", "支出时保留余额，原交易条件仍需满足");
    private readonly Option setMoney = new("设置金钱", "输入新的金钱余额", Amount);
    private readonly Option freeBuild = Toggle("设施建造免费", "免除设施的金钱建造费用");
    private readonly Option freeSalary = Toggle("员工工资免除", "免除员工工资费用");
    private readonly Option digging = Boost("员工挖掘效率", 1, 20);
    private readonly Option carrying = Boost("搬运石材数量", 1, 20);
    private readonly Option crafting = Boost("制作评价倍率", 1, 20);
    private readonly Option gear = Boost("游戏速率", 1, 5);
    private const long BalanceLimit = 999_999_999_999L;
    private static Gameplay? active;
    private static Gameplay? Live => active is { Ready: true } g ? g : null;
    private readonly Harmony hooks;
    private readonly Action<string> warn;
    private bool installed, failed, prepared;
    private IntPtr owner, form, save, user;
    private readonly HashSet<IntPtr> people = new(), clerks = new(), customers = new();
    private int slot = -1;

    public override Group Normal { get; }
    public override Group[] Groups { get; }
    public Gameplay(Harmony hooks, Action<string> warn)
    {
        this.hooks = hooks; this.warn = warn;
        Normal = new("", income, hearts, skills, walk) { ShowZoom = true };
        Groups = [new("资金与建设", income, keepMoney, setMoney, freeBuild, freeSalary),
            new("顾客与员工", hearts, skills, walk),
            new("金字塔工作", digging, carrying, crafting),
            new("速率与缩放", gear) { ShowZoom = true }];
        SetCheats(false);
    }

    public override void Prepare()
    {
        if (prepared || BaseScreen() == null) return;
        try
        {
            var values = AppData.GetInstance()?.sysSave_?.ints;
            int index = AppData.SYSSAVEI_OPEN_HIGHSPEED;
            if (values == null || index < 0 || index >= values.Length) return;
            if (values[index] == 0) values[index] = 1;
            prepared = true;
        }
        catch (Exception ex) { prepared = true; warn($"原生游戏速率选项不可用：{ex}"); }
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
            var app = BaseScreen() == nameof(GameForm) ? AppData.GetInstance() : null;
            var values = app?.save_?.lngs;
            int index = AppData.SAVEL_MONEY;
            if (app?.frmGame_ == null || AppData.udat_ == null || values == null || index < 0 || index >= values.Length)
            {
                if (Ready) Leave();
                Status = "进入金字塔经营画面后可用"; return;
            }
            if (!installed) { active = this; Install(); installed = true; }
            int currentSlot = AppData.currentSaveSlot_;
            if (owner != app.Pointer || form != app.frmGame_.Pointer || save != app.save_!.Pointer || user != AppData.udat_.Pointer || slot != currentSlot)
            {
                Reset(); Session++;
                (owner, form, save, user, slot) = (app.Pointer, app.frmGame_.Pointer, app.save_.Pointer, AppData.udat_.Pointer, currentSlot);
            }
            RefreshMembers(app);
            Balance = values[index]; Limit = Math.Max(Balance, BalanceLimit);
            Status = $"金钱   {Balance:N0}"; Ready = true; failed = false;
        }
        catch (Exception ex)
        {
            if (Ready) Leave();
            Status = "暂时无法读取金字塔数据";
            if (!failed) warn(ex.ToString());
            failed = true;
        }
    }

    public static void Detach() => active = null;
    private static void Leave()
    {
        if (active is not { } g) return;
        g.Ready = false; g.Session++; g.Reset();
        (g.owner, g.form, g.save, g.user, g.slot) = (IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, -1);
        g.people.Clear(); g.clerks.Clear(); g.customers.Clear();
    }
    private bool Owns(AppData? app) => app != null && app.Pointer == owner &&
        app.frmGame_?.Pointer == form && app.save_?.Pointer == save &&
        AppData.udat_?.Pointer == user && AppData.currentSaveSlot_ == slot;
    // Refresh once per panel tick, not once per character movement or work calculation.
    private void RefreshMembers(AppData app)
    {
        people.Clear(); clerks.Clear(); customers.Clear();
        if (AppData.udat_?.humans_ is { } humans)
            for (int i = 0; i < humans.Size(); i++)
                if (humans.Get(i) is { } human) people.Add(human.Pointer);
        if (app.clerkData_ is { } staff)
            for (int i = 0; i < staff.Length; i++)
                if (staff[i] is { } clerk) clerks.Add(clerk.Pointer);
        if (app.customerData_ is { } guests)
            for (int i = 0; i < guests.Length; i++)
                if (guests[i] is { } customer) customers.Add(customer.Pointer);
    }
    private bool Owns(Human h, AppData app) => Owns(app) && people.Contains(h.Pointer);
    private bool Owns(ClerkData clerk, AppData app) => Owns(app) && clerks.Contains(clerk.Pointer);
    private bool Owns(CustomerData customer, AppData app) => Owns(app) && customers.Contains(customer.Pointer);

    private void Install()
    {
        var all = Items.ToArray();
        Bind(typeof(AppData), nameof(AppData.LoadGame), nameof(Leave), false, all, [typeof(int)]);
        Bind(typeof(AppData), nameof(AppData.LoadGame), nameof(Leave), false, all, [typeof(int), typeof(bool)]);
        Bind(typeof(AppData), nameof(AppData.NewGame), nameof(Leave), false, all, [typeof(int), typeof(string)]);
        Bind(typeof(TitleForm), nameof(TitleForm.Init), nameof(Leave), false, all, Type.EmptyTypes);
        Bind(typeof(AppData), nameof(AppData.AddMoney), nameof(AddMoney), false, [income, keepMoney], [typeof(int), typeof(int)]);
        Bind(typeof(AppData), nameof(AppData.SubMoney), nameof(SubMoney), false, [keepMoney], [typeof(int), typeof(int)]);
        Bind(typeof(Human), nameof(Human.UpdateSpeedRate), nameof(Walk), true, [walk], [typeof(float)]);
        Bind(typeof(CustomerData), nameof(CustomerData.AddHeart), nameof(AddHeart), false, [hearts], [typeof(int)]);
        Bind(typeof(ClerkData), nameof(ClerkData.AddSkill), nameof(AddSkill), false, [skills], [typeof(int), typeof(int)]);
        Bind(typeof(ClerkData), nameof(ClerkData.GetSalary), nameof(Salary), true, [freeSalary], Type.EmptyTypes);
        Bind(typeof(Human), nameof(Human.GetDigValue), nameof(Dig), true, [digging], Type.EmptyTypes);
        Bind(typeof(Human), nameof(Human.GetCarryStoneNum), nameof(Carry), true, [carrying], Type.EmptyTypes);
        Bind(typeof(Human), nameof(Human.GetCraftAddValueEva), nameof(Craft), true, [crafting], [typeof(ClerkData)]);
        Bind(typeof(TenantData), nameof(TenantData.GetBuildCost), nameof(BuildCost), true, [freeBuild], [typeof(TenantData)]);
        Bind(typeof(TenantData), nameof(TenantData.GetBuildCost), nameof(BuildCost), true, [freeBuild], [typeof(TenantData), typeof(int)]);
        Bind(typeof(kairo.unity.form.FormManagerBase), "GetTargetFps", nameof(FrameRate), true, [gear], Type.EmptyTypes);
    }
    public override long Current(Option option) => option == setMoney && Ready && AppData.GetInstance() is { } app && Owns(app)
        && app.save_?.lngs is { } values && AppData.SAVEL_MONEY >= 0 && AppData.SAVEL_MONEY < values.Length ? values[AppData.SAVEL_MONEY] : 0;
    public override long Maximum(Option option) => Math.Max(Current(option), BalanceLimit);
    public override string Preview(Option action) => "";
    public override string Execute(Option action, long? amount)
    {
        if (!Cheats || !Ready || !action.Available || action != setMoney || BaseScreen() != nameof(GameForm) ||
            AppData.GetInstance() is not { } app || !Owns(app) || app.save_?.lngs is not { } values)
            return "当前金字塔会话不可用";
        int index = AppData.SAVEL_MONEY;
        if (index < 0 || index >= values.Length) return "余额数据不可用";
        if (amount is not long value || value < 0 || value > Maximum(action)) return "数值超出当前上限";
        values[index] = value; Balance = value;
        return $"当前金钱   {value:N0}";
    }
}

