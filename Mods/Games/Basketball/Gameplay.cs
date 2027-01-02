using data;
using form;
using game;
using HarmonyLib;
using kairo.unity.form;
using main;

namespace KairoMods;

internal sealed partial class Gameplay : Controls
{
    private static Option Boost(string name, int normal = 1, int max = 100) =>
        new(name, $"可输入 1 至 {max} 倍", ControlKind.Factor, max) { NormalMax = normal };
    private static Option Toggle(string name, string hint) => new(name, hint, ControlKind.Switch);
    private readonly Option income = Boost("资金收入", 2);
    private readonly Option research = Boost("研究点获得", 2);
    private readonly Option exp = Boost("球员储备经验", 2);
    private readonly Option scout = Boost("球探经验", 2);
    private readonly Option gear = Boost("游戏速率", 1, 5);
    private readonly Option keepMoney = Toggle("资金不减", "支出时保留资金，原有支付条件仍生效");
    private readonly Option keepResearch = Toggle("研究点不减", "消费时保留研究点");
    private readonly Option townStamina = Toggle("球员日常体力不减", "仅作用于球队成员");
    private readonly Option matchStamina = Toggle("球员比赛体力不减", "仅作用于球队成员");
    private readonly Option setMoney = new("设置资金", "输入新的资金余额", ControlKind.Amount);
    private readonly Option setSatisfy = new("设置满意点", "输入新的满意点数量", ControlKind.Amount);
    private readonly Option setTraining = new("设置训练点", "输入新的训练点数量", ControlKind.Amount);
    private readonly Option setShopping = new("设置购物点", "输入新的购物点数量", ControlKind.Amount);
    private const long MoneyLimit = 999_999_999_999L;
    private readonly Harmony hooks;
    private readonly Action<string> warn;
    private static Gameplay? active;
    private static Gameplay? Live => active is { Ready: true, ioDepth: 0 } g ? g : null;
    private bool installed, failed, prepared;
    private int ioDepth;
    private IntPtr owner, form, save, user;
    private int slot = -1;
    private float rosterFrame = -1;
    private readonly HashSet<IntPtr> roster = new();
    [ThreadStatic] private static int moneyDepth;
    [ThreadStatic] private static int researchDepth;
    public override Group Normal { get; }
    public override Group[] Groups { get; }

    public Gameplay(Harmony hooks, Action<string> warn)
    {
        this.hooks = hooks;
        this.warn = warn;
        Normal = new("", income, research, exp, scout) { ShowZoom = true };
        Groups = [
            new("资金与研究点", income, keepMoney, setMoney, research, keepResearch, setSatisfy, setTraining, setShopping),
            new("球员与球探", exp, scout, townStamina, matchStamina),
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

    private void Install()
    {
        var all = Items.ToArray();
        Bind(typeof(AppData), nameof(AppData.NewGame), nameof(Leave), false, all, [typeof(int), typeof(string)]);
        Bind(typeof(AppData), nameof(AppData.LoadGame), nameof(Leave), false, all, [typeof(int), typeof(bool)]);
        Bind(typeof(TitleForm), nameof(TitleForm.Init), nameof(Leave), false, all, []);
        Bind(typeof(AppData), nameof(AppData._saveGame), nameof(BeginTransfer), false, all, [typeof(bool)], nameof(EndTransfer));
        Bind(typeof(AppData), nameof(AppData.AddMoney), nameof(AddMoney), false, [income, keepMoney], [typeof(long), typeof(int)], nameof(MoneyExit));
        Bind(typeof(AppData), nameof(AppData.SubMoney), nameof(SubMoneyLong), false, [income, keepMoney], [typeof(long), typeof(int)], nameof(MoneyExit));
        Bind(typeof(AppData), nameof(AppData.SubMoney), nameof(SubMoneyInt), false, [income, keepMoney], [typeof(int), typeof(int)], nameof(MoneyExit));
        Bind(typeof(UserData), nameof(UserData.Add_researchPoint), nameof(AddResearch), false, [research, keepResearch], [typeof(int), typeof(int)], nameof(ResearchExit));
        Bind(typeof(UserData), nameof(UserData.Sub_researchPoint), nameof(SubResearch), false, [research, keepResearch], [typeof(int), typeof(int)], nameof(ResearchExit));
        Bind(typeof(UserData), nameof(UserData.AddScoutExp), nameof(ScoutExp), false, [scout], [typeof(int), typeof(int), typeof(bool)]);
        Bind(typeof(PlayerData), nameof(PlayerData.Stock_exp), nameof(StockExp), false, [exp], [typeof(int)]);
        Bind(typeof(PlayerData), nameof(PlayerData.Decrease_townStamina), nameof(TownStamina), false, [townStamina], [typeof(int)]);
        Bind(typeof(PlayerData), nameof(PlayerData.Decrease_matchStamina), nameof(MatchStamina), false, [matchStamina], [typeof(int)]);
        Bind(typeof(FormManagerBase), "GetTargetFps", nameof(FrameRate), true, [gear], []);
    }
    public override void Prepare()
    {
        if (prepared || BaseScreen() == null) return;
        try
        {
            var app = AppData.GetInstance();
            if (app?.sysSave_ == null) return;
            if (!app.Is_openHighSpeed()) app.Set_openHighSpeed(true);
            prepared = true;
        }
        catch (Exception ex)
        {
            prepared = true;
            warn($"原生高速选项不可用：{ex}");
        }
    }

    public override void Refresh()
    {
        try
        {
            var app = BaseScreen() == nameof(GameForm) ? AppData.GetInstance() : null;
            var u = AppData.udat_;
            var balances = app?.save_?.lngs;
            int index = AppData.SAVEL_MONEY;
            if (app?.frmGame_ == null || app.save_ == null || u == null || GameForm.udat_?.Pointer != u.Pointer ||
                balances == null || index < 0 || index >= balances.Length)
            {
                if (Ready) Leave();
                Status = "进入篮球俱乐部经营画面后可用";
                return;
            }
            if (!installed) { active = this; Install(); installed = true; }
            int current = AppData.currentSaveSlot_;
            if (owner != app.Pointer || form != app.frmGame_.Pointer || save != app.save_.Pointer || user != u.Pointer || slot != current)
            {
                Reset(); Session++;
                roster.Clear(); rosterFrame = -1;
                (owner, form, save, user, slot) = (app.Pointer, app.frmGame_.Pointer, app.save_.Pointer, u.Pointer, current);
            }
            Balance = balances[index];
            Limit = Math.Max(Balance, MoneyLimit);
            Status = $"资金 {Balance:N0}";
            Ready = true;
            failed = false;
        }
        catch (Exception ex)
        {
            if (Ready) Leave();
            Status = "暂时无法读取俱乐部数据";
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
        g.roster.Clear();
        g.rosterFrame = -1;
        (g.owner, g.form, g.save, g.user, g.slot) = (IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, -1);
    }
    private static void BeginTransfer() { if (active is { } g) g.ioDepth++; }
    private static Exception? EndTransfer(Exception? __exception)
    {
        if (active is { ioDepth: > 0 } g) g.ioDepth--;
        return __exception;
    }
    private bool Owns(AppData? app) => app != null && app.Pointer == owner && app.frmGame_?.Pointer == form &&
        app.save_?.Pointer == save && AppData.udat_?.Pointer == user && GameForm.udat_?.Pointer == user &&
        AppData.currentSaveSlot_ == slot;
    private bool Owns(UserData? u) => u != null && u.Pointer == user && Owns(AppData.GetInstance());
    private bool Owns(PlayerData? player)
    {
        if (player == null || AppData.udat_ is not { } u || !Owns(u)) return false;
        float frame = UnityEngine.Time.unscaledTime;
        if (rosterFrame != frame)
        {
            roster.Clear();
            rosterFrame = -1;
            if (u.memberPlayerDataList_ is not { } list) return false;
            for (int i = 0; i < list.Size(); i++)
                if (list.Get(i) is { } member) roster.Add(member.Pointer);
            rosterFrame = frame;
        }
        return roster.Contains(player.Pointer);
    }
    private int PointIndex(Option option) => option == setSatisfy ? UserData.RESEARCHP_SATISFY :
        option == setTraining ? UserData.RESEARCHP_TRAINING : option == setShopping ? UserData.RESEARCHP_SHOPPING : -1;

    public override long Current(Option option)
    {
        if (!Ready || AppData.GetInstance() is not { } app || !Owns(app)) return 0;
        if (option == setMoney) return app.save_.lngs[AppData.SAVEL_MONEY];
        int index = PointIndex(option);
        var points = AppData.udat_.researchPoint_;
        return points != null && index >= 0 && index < points.Length ? points[index] : 0;
    }
    public override long Maximum(Option option) => Math.Max(option == setMoney ? MoneyLimit : 999_999_999, Current(option));
    public override string Preview(Option action) => "";
    public override string Execute(Option option, long? amount)
    {
        if (!Cheats || !Ready || ioDepth != 0 || !option.Available || BaseScreen() != nameof(GameForm) ||
            AppData.GetInstance() is not { } app || !Owns(app)) return "当前俱乐部会话不可用";
        if (amount is not long value || value < 0 || value > Maximum(option)) return "数值超出当前上限";
        if (option == setMoney) app.save_.lngs[AppData.SAVEL_MONEY] = value;
        else
        {
            int index = PointIndex(option);
            var points = AppData.udat_.researchPoint_;
            if (points == null || index < 0 || index >= points.Length || value > int.MaxValue) return "研究点数据不可用";
            points[index] = (int)value;
        }
        return $"当前{option.Label[2..]} {value:N0}";
    }

    private static long Scale(long value, int factor, long cap) => value <= 0 ? value : value > cap / factor ? Math.Max(value, cap) : value * factor;
    private static void AddMoney(AppData __instance, ref long __0)
    {
        bool top = moneyDepth++ == 0;
        if (!top || Live is not { } g || !g.Owns(__instance)) return;
        if (__0 > 0 && g.income.Enabled) __0 = Scale(__0, g.income.Value, MoneyLimit);
        else if (__0 < 0 && g.keepMoney.Enabled) __0 = 0;
    }
    private static void SubMoneyLong(AppData __instance, ref long __0)
    {
        bool top = moneyDepth++ == 0;
        if (top && __0 > 0 && Live is { } g && g.keepMoney.Enabled && g.Owns(__instance)) __0 = 0;
    }
    private static void SubMoneyInt(AppData __instance, ref int __0)
    {
        bool top = moneyDepth++ == 0;
        if (top && __0 > 0 && Live is { } g && g.keepMoney.Enabled && g.Owns(__instance)) __0 = 0;
    }
    private static Exception? MoneyExit(Exception? __exception)
    {
        if (moneyDepth > 0) moneyDepth--;
        return __exception;
    }
    private static void AddResearch(UserData __instance, ref int __1)
    {
        bool top = researchDepth++ == 0;
        if (!top || Live is not { } g || !g.Owns(__instance)) return;
        if (__1 > 0 && g.research.Enabled) __1 = (int)Scale(__1, g.research.Value, int.MaxValue / 2);
        else if (__1 < 0 && g.keepResearch.Enabled) __1 = 0;
    }
    private static void SubResearch(UserData __instance, ref int __1)
    {
        bool top = researchDepth++ == 0;
        if (top && __1 > 0 && Live is { } g && g.keepResearch.Enabled && g.Owns(__instance)) __1 = 0;
    }
    private static Exception? ResearchExit(Exception? __exception)
    {
        if (researchDepth > 0) researchDepth--;
        return __exception;
    }
    private static void ScoutExp(UserData __instance, ref int __1)
    {
        if (__1 > 0 && Live is { } g && g.scout.Enabled && g.Owns(__instance))
            __1 = (int)Scale(__1, g.scout.Value, int.MaxValue / 2);
    }
    private static void StockExp(PlayerData __instance, ref int __0)
    {
        if (__0 > 0 && Live is { } g && g.exp.Enabled && g.Owns(__instance))
            __0 = (int)Scale(__0, g.exp.Value, int.MaxValue / 2);
    }
    private static void TownStamina(PlayerData __instance, ref int __0)
    {
        if (__0 > 0 && Live is { } g && g.townStamina.Enabled && g.Owns(__instance)) __0 = 0;
    }
    private static void MatchStamina(PlayerData __instance, ref int __0)
    {
        if (__0 > 0 && Live is { } g && g.matchStamina.Enabled && g.Owns(__instance)) __0 = 0;
    }
}

