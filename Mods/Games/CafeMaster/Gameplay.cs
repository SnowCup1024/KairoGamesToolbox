using data;
using form;
using game;
using HarmonyLib;
using savedata;
using ui;
using static KairoMods.ControlKind;

namespace KairoMods;

internal static class GameInfo
{
    public const string Id = "snowcup.kairomods.cafemaster";
    public const string Process = "KairoGames.exe";
    public const string Title = "创意咖啡店物语";
    public const int Height = 920;
}

internal sealed partial class Gameplay : Controls
{
    private static Option Boost(string label, int normal = 1, int max = 100) =>
        new(label, $"可输入 1 至 {max} 倍", Factor, max) { NormalMax = normal };
    private static Option Toggle(string label, string hint) => new(label, hint, Switch);
    private readonly Option income = Boost("金钱收入", 2), pointGain = Boost("经营点获得", 2), medalGain = Boost("奖牌获得", 2);
    private readonly Option staffSpeed = Boost("员工移动速度", 3, 5), makeSpeed = Boost("菜单制作速度", 2, 20);
    private readonly Option keepMoney = Toggle("金钱不减", "支出时保留余额，原交易条件仍需满足");
    private readonly Option keepPoint = Toggle("经营点不减", "消费时保留余额，原交易条件仍需满足");
    private readonly Option keepMedal = Toggle("奖牌不减", "消费时保留余额，原交易条件仍需满足");
    private readonly Option setMoney = new("设置金钱", "输入新的金钱余额", Amount);
    private readonly Option setPoint = new("设置经营点", "输入新的经营点余额", Amount);
    private readonly Option setMedal = new("设置奖牌", "输入新的奖牌余额", Amount);
    private readonly Option requestPoint = Boost("顾客请求点", 1, 20), satisfaction = Boost("顾客满意度", 1, 20);
    private readonly Option freeTraining = Toggle("员工升级免费", "免除员工升级所需费用");
    private readonly Option freeHall = Toggle("大厅员工位免费", "免除增加大厅员工位的费用");
    private readonly Option freeKitchen = Toggle("厨房员工位免费", "免除增加厨房员工位的费用");
    private readonly Option gear = Boost("游戏速率", 1, 5);
    public override Group Normal { get; }
    public override Group[] Groups { get; }
    private const long BalanceLimit = 999_999_999_999L;
    private static Gameplay? active;
    private static Gameplay? Live => active is { Ready: true } g ? g : null;
    private readonly Harmony hooks;
    private readonly Action<string> warn;
    private bool installed, failed, prepared;
    private IntPtr owner, form, save;
    private int slot = -1;

    public Gameplay(Harmony hooks, Action<string> warn)
    {
        this.hooks = hooks; this.warn = warn;
        Normal = new("", income, pointGain, medalGain, staffSpeed, makeSpeed) { ShowZoom = true };
        Groups = [new("资金与经营点", keepMoney, income, setMoney, keepPoint, pointGain, setPoint),
            new("奖牌", keepMedal, medalGain, setMedal),
            new("咖啡店经营", staffSpeed, makeSpeed, satisfaction, requestPoint),
            new("员工", freeTraining, freeHall, freeKitchen), new("速率与缩放", gear) { ShowZoom = true }];
        SetCheats(false);
    }

    public override void Prepare()
    {
        if (prepared || BaseScreen() == null) return;
        try {
            var values = AppData.GetInstance()?.sysSave_?.ints;
            int index = SystemData.SYSSAVEI_OPEN_HIGHSPEED;
            if (values == null || index < 0 || index >= values.Length || values[index] == null) return;
            if (values[index].Value == 0) values[index].Value = 1;
            prepared = true;
        } catch (Exception ex) { prepared = true; warn($"原生游戏速率选项不可用：{ex}"); }
    }
    private void Bind(Type type, string method, string patch, bool after, Option[] affected, Type[] args)
    {
        try {
            var target = AccessTools.Method(type, method, args) ?? throw new MissingMethodException(type.FullName, method);
            var handler = new HarmonyMethod(typeof(Gameplay), patch);
            hooks.Patch(target, prefix: after ? null : handler, postfix: after ? handler : null);
        } catch (Exception ex) { foreach (var option in affected) option.Available = false; warn($"{type.Name}.{method} 无法启用：{ex}"); }
    }
    public override void Refresh()
    {
        try {
            var app = BaseScreen() == nameof(GameForm) ? AppData.GetInstance() : null;
            var balances = app?.save_?.lngs;
            int[] indices = [SaveData.SAVEL_MONEY, SaveData.SAVEL_POINT, SaveData.SAVEL_MEDAL];
            if (app?.frmGame_ == null || balances == null || indices.Any(i => i < 0 || i >= balances.Length || balances[i] == null)) {
                if (Ready) Leave(); Status = "进入咖啡店经营画面后可用"; return;
            }
            if (!installed) { active = this; Install(); installed = true; }
            int currentSlot = AppData.CurrentSaveSlot;
            if (owner != app.Pointer || form != app.frmGame_.Pointer || save != app.save_!.Pointer || slot != currentSlot) {
                Reset(); Session++; (owner, form, save, slot) = (app.Pointer, app.frmGame_.Pointer, app.save_.Pointer, currentSlot);
            }
            Balance = Read(app, SaveData.SAVEL_MONEY); Limit = Math.Max(BalanceLimit, Balance);
            Status = $"金钱 {Balance:N0}";
            Ready = true; failed = false;
        } catch (Exception ex) { if (Ready) Leave(); Status = "暂时无法读取咖啡店数据"; if (!failed) warn(ex.ToString()); failed = true; }
    }
    public static void Detach() => active = null;
    private static void Leave() {
        if (active is not { } g) return;
        g.Ready = false; g.Session++; g.Reset(); (g.owner, g.form, g.save, g.slot) = (IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, -1);
    }
    private bool Owns(AppData? app) => app != null && app.Pointer == owner && app.save_?.Pointer == save &&
        app.frmGame_?.Pointer == form && AppData.CurrentSaveSlot == slot;
    private static bool OwnsCurrent(Gameplay g) => AppData.GetInstance() is { } app && g.Owns(app);
    private bool Owns(Human human, AppData app) => Owns(app) && human.map_ != null && app.map_ != null && human.map_.Pointer == app.map_.Pointer;
    private bool Owns(ClerkData clerk, AppData app) {
        if (!Owns(app) || app.clerks_ is not { } list) return false;
        for (int i = 0; i < list.Count; i++) if (list[i]?.Pointer == clerk.Pointer) return true;
        return false;
    }
    private static long Read(AppData app, int index) => app.save_?.lngs is { } values && index >= 0 && index < values.Length && values[index] != null ? values[index].Value : 0;
    private int IndexFor(Option option) => option == setMoney ? SaveData.SAVEL_MONEY : option == setPoint ? SaveData.SAVEL_POINT : SaveData.SAVEL_MEDAL;
    public override long Current(Option option) => Ready && AppData.GetInstance() is { } app && Owns(app) &&
        (option == setMoney || option == setPoint || option == setMedal) ? Read(app, IndexFor(option)) : 0;
    public override long Maximum(Option option) => Math.Max(BalanceLimit, Current(option));
    public override string Preview(Option action) => "";
    public override string Execute(Option action, long? amount)
    {
        if (!Cheats || !Ready || !action.Available || BaseScreen() != nameof(GameForm) || AppData.GetInstance() is not { } app || !Owns(app) || app.save_?.lngs is not { } values) return "当前咖啡店会话不可用";
        if (action != setMoney && action != setPoint && action != setMedal) return "当前操作不可用";
        if (amount is not long value || value < 0 || value > Maximum(action)) return "数值超出可输入范围";
        int i = IndexFor(action); if (i < 0 || i >= values.Length || values[i] == null) return "余额数据不可用";
        values[i].Value = value; if (action == setMoney) Balance = value;
        return $"当前{action.Label[2..]}   {value:N0}";
    }
}



