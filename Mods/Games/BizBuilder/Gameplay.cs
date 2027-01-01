using data;
using form;
using game;
using HarmonyLib;
using kairo.unity.form;
using main;
using static KairoMods.ControlKind;

namespace KairoMods;

internal sealed partial class Gameplay : Controls
{
    private static Option Boost(string name, int normal = 1, int max = 100) =>
        new(name, $"正向数值倍率，可输入 1 至 {max} 倍", Factor, max) { NormalMax = normal };
    private static Option Toggle(string name, string hint) => new(name, hint, Switch);
    private readonly Option income = Boost("资金获得倍率", 2);
    private readonly Option research = Boost("研究点获得倍率", 2);
    private readonly Option walk = Boost("员工移动速度", 3, 5);
    private readonly Option keepMoney = Toggle("金钱不减", "支出时保留余额，原有支付条件仍生效");
    private readonly Option setMoney = new("设置金钱", "输入新的金钱余额", Amount);
    private readonly Option setCoin = new("设置研究币", "输入新的研究币数量", Amount);
    private readonly Option setHeart = new("设置爱心点", "输入新的爱心点数量", Amount);
    private readonly Option keepResearch = Toggle("研究点不减", "消费研究点时保留余额");
    private readonly Option staffExp = Boost("员工经验倍率", 2, 20);
    private readonly Option staffStamina = Toggle("员工体力不减", "我方员工工作时不消耗体力");
    private readonly Option salary = Toggle("员工工资免费", "免除我方员工工资");
    private readonly Option satisfaction = Boost("员工满意度获得倍率", 1, 20);
    private readonly Option researchExp = Boost("商品研究经验倍率", 1, 20);
    private readonly Option gear = Boost("游戏速率", 1, 5);
    public override Group Normal { get; }
    public override Group[] Groups { get; }
    private static Gameplay? active;
    private static Gameplay? Live => active is { Ready: true } g ? g : null;
    private readonly Harmony hooks;
    private readonly Action<string> warn;
    private bool installed, failed, prepared;
    private IntPtr owner, form, save, user;
    private int slot = -1;
    private const long BalanceLimit = 999_999_999_999L;
    [ThreadStatic] private static int moneyDepth;
    [ThreadStatic] private static int researchDepth;

    public Gameplay(Harmony hooks, Action<string> warn)
    {
        this.hooks = hooks; this.warn = warn;
        Normal = new("", income, research, walk, staffExp) { ShowZoom = true };
        Groups = [
            new("资金与研究", keepMoney, income, setMoney, keepResearch, research, setCoin, setHeart, researchExp),
            new("员工经营", walk, staffExp, staffStamina, salary, satisfaction),
            new("速率与缩放", gear) { ShowZoom = true }
        ];
        SetCheats(false);
    }

    private void Bind(Type type, string method, string patch, bool after, Option[] affected, Type[] args, string? finalizer = null)
    {
        try
        {
            var target = AccessTools.Method(type, method, args) ?? throw new MissingMethodException(type.FullName, method);
            var handler = new HarmonyMethod(typeof(Gameplay), patch);
            hooks.Patch(target, prefix: after ? null : handler, postfix: after ? handler : null,
                finalizer: finalizer == null ? null : new HarmonyMethod(typeof(Gameplay), finalizer));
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
            int index = AppData.SYSSAVEI_OPEN_HIGHSPEED;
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
            if (BaseScreen() != nameof(GameForm))
            {
                if (Ready) Leave();
                Status = "进入商店街经营画面后可用";
                return;
            }
            var app = AppData.GetInstance();
            var u = AppData.udat_;
            var balances = app?.save_?.lngs;
            int index = AppData.SAVEL_MONEY;
            if (app?.frmGame_ == null || app.save_ == null || u == null || app.frmGame_.udat_?.Pointer != u.Pointer ||
                balances == null || index < 0 || index >= balances.Length)
            {
                if (Ready) Leave();
                Status = "进入商店街经营画面后可用";
                return;
            }
            if (!installed) { active = this; Install(); installed = true; }
            int currentSlot = AppData.currentSaveSlot_;
            if (owner != app.Pointer || form != app.frmGame_.Pointer || save != app.save_.Pointer ||
                user != u.Pointer || slot != currentSlot)
            {
                Reset(); Session++;
                (owner, form, save, user, slot) = (app.Pointer, app.frmGame_.Pointer, app.save_.Pointer, u.Pointer, currentSlot);
            }
            Balance = balances[index];
            Limit = Math.Max(BalanceLimit, Balance);
            Status = $"金钱 {Balance:N0}";
            Ready = true; failed = false;
        }
        catch (Exception ex)
        {
            if (Ready) Leave();
            Status = "暂时无法读取商店街经营数据";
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
    }
    private bool Owns(AppData? app) => app != null && app.Pointer == owner && app.frmGame_?.Pointer == form &&
        app.save_?.Pointer == save && AppData.udat_?.Pointer == user && app.frmGame_?.udat_?.Pointer == user &&
        AppData.currentSaveSlot_ == slot;
    private bool Owns(UserData? data) => data != null && data.Pointer == user && Owns(AppData.GetInstance());
    private bool Owns(GuestData? clerk)
    {
        if (clerk == null || AppData.udat_ is not { } u || !Owns(u)) return false;
        return u.GetClerkData(clerk.uid_)?.Pointer == clerk.Pointer;
    }
    private bool Owns(Human? human) => human != null && Owns(human.clerkData_);
    private static long Money(AppData app) => app.save_.lngs[AppData.SAVEL_MONEY];
    public override long Current(Option option)
    {
        if (!Ready || AppData.GetInstance() is not { } app || !Owns(app)) return 0;
        if (option == setMoney) return Money(app);
        int index = option == setCoin ? UserData.RP_COIN : option == setHeart ? UserData.RP_HEART : -1;
        var points = AppData.udat_?.researchPoint_;
        return points != null && index >= 0 && index < points.Length ? points[index] : 0;
    }
    public override long Maximum(Option option) => option == setMoney ? Math.Max(BalanceLimit, Current(option)) :
        Math.Max(999_999_999, Current(option));
    public override string Preview(Option action) => "";
    public override string Execute(Option action, long? amount)
    {
        if (!Cheats || !Ready || !action.Available || BaseScreen() != nameof(GameForm) ||
            AppData.GetInstance() is not { } app || !Owns(app)) return "当前商店街会话不可用";
        if (action != setMoney && action != setCoin && action != setHeart) return "当前操作不可用";
        if (amount is not long value || value < 0 || value > Maximum(action)) return "数值超出可输入范围";
        if (action == setMoney)
        {
            app.save_.lngs[AppData.SAVEL_MONEY] = value;
            Balance = value;
        }
        else
        {
            int index = action == setCoin ? UserData.RP_COIN : UserData.RP_HEART;
            var points = AppData.udat_?.researchPoint_;
            if (points == null || index < 0 || index >= points.Length || value > int.MaxValue) return "研究点数据不可用";
            points[index] = (int)value;
        }
        return $"当前{action.Label[2..]}   {value:N0}";
    }
    private void Install()
    {
        Option[] all = Items.ToArray();
        Bind(typeof(AppData), nameof(AppData.LoadGame), nameof(Leave), false, all, [typeof(int)]);
        Bind(typeof(AppData), nameof(AppData.LoadGame), nameof(Leave), false, all, [typeof(int), typeof(bool)]);
        Bind(typeof(AppData), nameof(AppData.NewGame), nameof(Leave), false, all, [typeof(int), typeof(string)]);
        Bind(typeof(TitleForm), nameof(TitleForm.Init), nameof(Leave), false, all, Type.EmptyTypes);
        Bind(typeof(AppData), nameof(AppData.AddMoney), nameof(AddMoney), false, [income, keepMoney], [typeof(long), typeof(int)], nameof(MoneyExit));
        Bind(typeof(AppData), nameof(AppData.SubMoney), nameof(SubMoney), false, [income, keepMoney], [typeof(long), typeof(int)], nameof(MoneyExit));
        Bind(typeof(UserData), nameof(UserData.AddResearchPoint), nameof(AddResearch), false, [research, keepResearch], [typeof(int), typeof(int)], nameof(ResearchExit));
        Bind(typeof(UserData), nameof(UserData.SubResearchPoint), nameof(SubResearch), false, [research, keepResearch], [typeof(int), typeof(int)], nameof(ResearchExit));
        Bind(typeof(Human), nameof(Human.GetMoveSpeedEva), nameof(Walk), true, [walk], Type.EmptyTypes);
        Bind(typeof(Human), nameof(Human.StockExp), nameof(StaffExp), false, [staffExp], [typeof(int)]);
        Bind(typeof(GuestData), nameof(GuestData.DecreasePhysical), nameof(Physical), false, [staffStamina], [typeof(int), typeof(int)]);
        Bind(typeof(GuestData), nameof(GuestData.GetSallary), nameof(Salary), true, [salary], Type.EmptyTypes);
        Bind(typeof(GuestData), nameof(GuestData.AddSatisfaction), nameof(Satisfaction), false, [satisfaction], [typeof(int), typeof(int)]);
        Bind(typeof(UserData), nameof(UserData.GetResearchGetExpEva), nameof(ResearchExp), true, [researchExp],
            [typeof(GuestData), typeof(StoreFormData), typeof(ItemData), typeof(int)]);
        Bind(typeof(FormManagerBase), "GetTargetFps", nameof(FrameRate), true, [gear], Type.EmptyTypes);
    }
}



