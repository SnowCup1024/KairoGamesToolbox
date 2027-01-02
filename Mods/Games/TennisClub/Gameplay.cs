using data;
using form;
using game;
using HarmonyLib;
using kairo.unity.form;
using main;

namespace KairoMods;
internal sealed partial class Gameplay : Controls
{
    private static Option Boost(string label, int normal = 1, int max = 100) => new(label, $"可输入 1 至 {max} 倍", ControlKind.Factor, max) { NormalMax = normal };
    private static Option Toggle(string label, string hint) => new(label, hint, ControlKind.Switch);
    private readonly Option income = Boost("资金收入", 2);
    private readonly Option research = Boost("研究点获得", 2);
    private readonly Option exp = Boost("球员经验", 2, 20);
    private readonly Option walk = Boost("球员移动速度", 3, 5);
    private readonly Option gear = Boost("游戏速率", 1, 5);
    private readonly Option keepMoney = Toggle("资金不减", "支出时保留资金，支付条件仍需满足");
    private readonly Option keepResearch = Toggle("研究点不减", "消费研究点时保留余额");
    private readonly Option stamina = Toggle("我方球员体力不减", "仅作用于俱乐部成员");
    private readonly Option setMoney = new("设置资金", "输入新的资金余额", ControlKind.Amount);
    private const long MoneyLimit = 999_999_999_999L;
    private readonly Harmony hooks;
    private readonly Action<string> warn;
    private static Gameplay? active;
    private static Gameplay? Live => active is { Ready: true, ioDepth: 0 } g ? g : null;
    private bool installed, prepared, failed;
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
        Normal = new("", income, research, exp, walk) { ShowZoom = true };
        Groups = [new("资金与研究", income, keepMoney, setMoney, research, keepResearch), new("球员", exp, walk, stamina), new("速率与缩放", gear) { ShowZoom = true }];
        SetCheats(false);
    }
    private void Bind(Type type, string method, string handler, bool after, Option[] affected, Type[] args, string? finalizer = null)
    {
        try
        {
            var target = AccessTools.Method(type, method, args) ?? throw new MissingMethodException(type.FullName, method);
            var patch = new HarmonyMethod(typeof(Gameplay), handler);
            hooks.Patch(target, prefix: after ? null : patch, postfix: after ? patch : null,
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
        Bind(typeof(AppData), nameof(AppData.LoadGame), nameof(Leave), false, all, [typeof(int)]);
        Bind(typeof(AppData), nameof(AppData.LoadGame), nameof(Leave), false, all, [typeof(int), typeof(bool)]);
        Bind(typeof(AppData), nameof(AppData.NewGame), nameof(Leave), false, all, [typeof(int), typeof(string)]);
        Bind(typeof(TitleForm), nameof(TitleForm.Init), nameof(Leave), false, all, []);
        Bind(typeof(AppData), nameof(AppData.SaveGame), nameof(BeginTransfer), false, all, [typeof(bool)], nameof(EndTransfer));
        Bind(typeof(AppData), nameof(AppData.AddMoney), nameof(AddMoney), false, [income, keepMoney], [typeof(long), typeof(int)], nameof(MoneyExit));
        Bind(typeof(AppData), nameof(AppData.SubMoney), nameof(SubMoney), false, [income, keepMoney], [typeof(long), typeof(int)], nameof(MoneyExit));
        Bind(typeof(AppData), nameof(AppData.SubMoney), nameof(SubMoneyInt), false, [income, keepMoney], [typeof(int), typeof(int)], nameof(MoneyExit));
        Bind(typeof(UserData), nameof(UserData.AddResearchPoint), nameof(AddResearch), false, [research, keepResearch], [typeof(int), typeof(int)], nameof(ResearchExit));
        Bind(typeof(UserData), nameof(UserData.SubResearchPoint), nameof(SubResearch), false, [research, keepResearch], [typeof(int), typeof(int)], nameof(ResearchExit));
        Bind(typeof(PlayerData), nameof(PlayerData.StockExp), nameof(Experience), false, [exp], [typeof(int)]);
        Bind(typeof(Player), nameof(Player.GetMoveSpeed), nameof(MoveSpeed), true, [walk], []);
        Bind(typeof(Player), nameof(Player.Decre_staminaRalley), nameof(Stamina), false, [stamina], [typeof(int)]);
        Bind(typeof(Player), nameof(Player.Decre_staminaGame), nameof(Stamina), false, [stamina], []);
        Bind(typeof(FormManagerBase), "GetTargetFps", nameof(FrameRate), true, [gear], []);
    }
    private static void BeginTransfer() { if (active is { } g) g.ioDepth++; }
    private static Exception? EndTransfer(Exception? __exception)
    {
        if (active is { } g && g.ioDepth > 0) g.ioDepth--;
        return __exception;
    }
    public static void Detach() => active = null;
    private void ClearRoster()
    {
        rosterFrame = -1;
        roster.Clear();
    }
    private static void Leave()
    {
        if (active is not { } g) return;
        g.Ready = false;
        g.Session++;
        g.Reset();
        g.ClearRoster();
        (g.owner, g.form, g.save, g.user, g.slot) = (IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, -1);
    }
    public override void Prepare()
    {
        if (prepared || BaseScreen() == null) return;
        try
        {
            var values = AppData.GetInstance()?.sysSave_?.ints;
            int i = AppData.SYSSAVEI_OPEN_HIGHSPEED;
            if (values == null || i < 0 || i >= values.Length) return;
            if (values[i] == 0) values[i] = 1;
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
            if (BaseScreen() != nameof(GameForm))
            {
                if (Ready) Leave();
                Status = "进入俱乐部经营画面后可用";
                return;
            }
            var app = AppData.GetInstance();
            var u = AppData.udat_;
            var values = app?.save_?.lngs;
            int i = AppData.SAVEL_MONEY;
            if (app?.frmGame_ == null || app.save_ == null || u == null || app.frmGame_.udat_?.Pointer != u.Pointer || values == null || i < 0 || i >= values.Length)
            {
                if (Ready) Leave();
                Status = "进入俱乐部经营画面后可用";
                return;
            }
            if (!installed)
            {
                active = this;
                Install();
                installed = true;
            }
            int s = AppData.currentSaveSlot_;
            if (owner != app.Pointer || form != app.frmGame_.Pointer || save != app.save_.Pointer || user != u.Pointer || slot != s)
            {
                Reset();
                Session++;
                ClearRoster();
                (owner, form, save, user, slot) = (app.Pointer, app.frmGame_.Pointer, app.save_.Pointer, u.Pointer, s);
            }
            Balance = values[i];
            Limit = Math.Max(Balance, MoneyLimit);
            Status = $"资金   {Balance:N0}";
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
    private bool Owns(AppData? app) => app != null && app.Pointer == owner && app.frmGame_?.Pointer == form && app.save_?.Pointer == save && AppData.udat_?.Pointer == user && app.frmGame_?.udat_?.Pointer == user && AppData.currentSaveSlot_ == slot;
    private bool Owns(UserData? u) => u != null && u.Pointer == user && Owns(AppData.GetInstance());
    private bool Owns(PlayerData? player)
    {
        if (player == null || AppData.udat_ is not { } u || !Owns(u) || u.memberPlayerDataList_ is not { } list) return false;
        float frame = UnityEngine.Time.unscaledTime;
        if (rosterFrame != frame)
        {
            roster.Clear();
            rosterFrame = -1;
            for (int i = 0; i < list.Size(); i++)
                if (list.Get(i) is { } member) roster.Add(member.Pointer);
            rosterFrame = frame;
        }
        return roster.Contains(player.Pointer);
    }
    private bool Owns(Player? player) => player != null && Owns(player.GetPlayerData());
    private static long Money(AppData app) => app.save_.lngs[AppData.SAVEL_MONEY];
    public override long Current(Option option) => Ready && option == setMoney && AppData.GetInstance() is { } app && Owns(app) ? Money(app) : 0;
    public override long Maximum(Option option) => Math.Max(MoneyLimit, Current(option));
    public override string Preview(Option action) => "";
    public override string Execute(Option action, long? amount)
    {
        if (!Cheats || !Ready || ioDepth != 0 || !action.Available || action != setMoney || BaseScreen() != nameof(GameForm) || AppData.GetInstance() is not { } app || !Owns(app)) return "当前俱乐部会话不可用";
        if (amount is not long value || value < 0 || value > Maximum(action)) return "数值超出当前上限";
        app.save_.lngs[AppData.SAVEL_MONEY] = value;
        Balance = value;
        return $"当前资金   {value:N0}";
    }
    private static int Scale(int value, Option option) => value > 0 && value < int.MaxValue / 2 && option.Enabled
        ? (int)Math.Min(int.MaxValue / 2L, (long)value * option.Value) : value;
    private static void AddMoney(AppData __instance, ref long __0)
    {
        bool outer = moneyDepth++ == 0;
        if (!outer || Live is not { } g || !g.Owns(__instance)) return;
        if (__0 < 0 && g.keepMoney.Enabled) __0 = 0;
        else if (__0 > 0 && g.income.Enabled)
        {
            long now = Money(__instance);
            if (now >= 0 && now < MoneyLimit)
            {
                long room = MoneyLimit - now;
                if (__0 < room) __0 = __0 > room / g.income.Value ? room : __0 * g.income.Value;
            }
        }
    }
    private static void SubMoney(AppData __instance, ref long __0)
    {
        bool outer = moneyDepth++ == 0;
        if (outer && __0 > 0 && Live is { } g && g.keepMoney.Enabled && g.Owns(__instance)) __0 = 0;
    }
    private static void SubMoneyInt(AppData __instance, ref int __0)
    {
        bool outer = moneyDepth++ == 0;
        if (outer && __0 > 0 && Live is { } g && g.keepMoney.Enabled && g.Owns(__instance)) __0 = 0;
    }
    private static void MoneyExit() => moneyDepth = Math.Max(0, moneyDepth - 1);
    private static void AddResearch(UserData __instance, int __0, ref int __1)
    {
        bool outer = researchDepth++ == 0;
        if (!outer || Live is not { } g || !g.Owns(__instance)) return;
        if (__1 < 0 && g.keepResearch.Enabled) __1 = 0;
        else if (__1 > 0 && g.research.Enabled && __instance.researchPoint_ is { } points && __0 >= 0 && __0 < points.Length)
        {
            int now = points[__0];
            if (now >= 0 && now < 999_999_999)
            {
                long room = 999_999_999L - now;
                if (__1 < room) __1 = (int)Math.Min(room, (long)__1 * g.research.Value);
            }
        }
    }
    private static void SubResearch(UserData __instance, ref int __1)
    {
        bool outer = researchDepth++ == 0;
        if (outer && __1 > 0 && Live is { } g && g.keepResearch.Enabled && g.Owns(__instance)) __1 = 0;
    }
    private static void ResearchExit() => researchDepth = Math.Max(0, researchDepth - 1);
    private static void Experience(PlayerData __instance, ref int __0)
    {
        if (Live is { } g && g.Owns(__instance)) __0 = Scale(__0, g.exp);
    }
    private static void MoveSpeed(Player __instance, ref float __result)
    {
        if (__result > 0 && __result < 100000f && Live is { } g && g.walk.Enabled && g.Owns(__instance))
            __result = Math.Min(__result * g.walk.Value, 100000f);
    }
    private static bool Stamina(Player __instance) => Live is not { } g || !g.stamina.Enabled || !g.Owns(__instance);
}


