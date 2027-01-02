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
        new(name, $"正向获得倍率，输入 1 至 {max} 倍", Factor, max) { NormalMax = normal };
    private static Option Toggle(string name, string hint) => new(name, hint, Switch);
    private readonly Option income = Boost("金钱获得", 2);
    private readonly Option food = Boost("食物获得", 2);
    private readonly Option experience = Boost("开罗君经验", 2, 20);
    private readonly Option keepMoney = Toggle("金钱不减", "支出时保留金钱，原有购买条件仍生效");
    private readonly Option keepFood = Toggle("食物不减", "消耗食物时保留现有数量");
    private readonly Option setMoney = new("设置金钱", "输入新的金钱余额", Amount);
    private readonly Option setFood = new("设置食物", "输入新的食物数量", Amount);
    private readonly Option items = Boost("道具获得", 1, 20);
    private readonly Option keepItems = Toggle("道具不减", "消耗道具时保留数量");
    private readonly Option attack = Boost("开罗君攻击", 1, 5);
    private readonly Option speed = Boost("开罗君速度", 1, 5);
    private readonly Option gear = Boost("游戏速率", 1, 5);
    public override Group Normal { get; }
    public override Group[] Groups { get; }
    private static Gameplay? active;
    private static Gameplay? Live => active is { Ready: true } g ? g : null;
    private readonly Harmony hooks;
    private readonly Action<string> warn;
    private bool installed, failed, prepared;
    private IntPtr owner, form, save, player;
    private int slot = -1;

    public Gameplay(Harmony hooks, Action<string> warn)
    {
        this.hooks = hooks; this.warn = warn;
        Normal = new("", income, food, experience) { ShowZoom = true };
        Groups = [new("资源", income, keepMoney, setMoney, food, keepFood, setFood, items, keepItems),
            new("开罗君", experience, attack, speed), new("速率与缩放", gear) { ShowZoom = true }];
        SetCheats(false);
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
    public override void Refresh()
    {
        try
        {
            var app = BaseScreen() == nameof(GameForm) ? AppData.GetInstance() : null;
            if (app?.frmGame_ == null || app.save_ == null || app.player_ == null)
            {
                if (Ready) Leave();
                Status = "进入经营画面后可用"; return;
            }
            if (!installed) { active = this; Install(); installed = true; }
            int currentSlot = AppData.currentSaveSlot_;
            if (owner != app.Pointer || form != app.frmGame_.Pointer || save != app.save_.Pointer ||
                player != app.player_.Pointer || slot != currentSlot)
            {
                Reset(); Session++;
                (owner, form, save, player, slot) = (app.Pointer, app.frmGame_.Pointer, app.save_.Pointer, app.player_.Pointer, currentSlot);
            }
            Balance = app.player_.GetMoney(); Limit = Math.Max(999_999_999, Balance);
            Status = $"金钱 {Balance:N0}";
            Ready = true; failed = false;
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
        g.Ready = false; g.Session++; g.Reset();
        (g.owner, g.form, g.save, g.player, g.slot) = (IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, -1);
    }
    private bool Owns(AppData? app) => app != null && app.Pointer == owner && app.frmGame_?.Pointer == form &&
        app.save_?.Pointer == save && app.player_?.Pointer == player && AppData.currentSaveSlot_ == slot;
    private bool Owns(Player? p) => p != null && p.Pointer == player && Owns(AppData.GetInstance());
    private bool Owns(Item item)
    {
        var app = AppData.GetInstance();
        if (!Owns(app) || app?.itemData_ == null) return false;
        foreach (var entry in app.itemData_) if (entry != null && entry.Pointer == item.Pointer) return true;
        return false;
    }
    public override long Current(Option option) => Ready && AppData.GetInstance() is { } app && Owns(app)
        ? option == setFood ? app.player_.foodPoint_ : app.player_.GetMoney() : 0;
    public override long Maximum(Option option) => option == setFood ? Math.Max(0, Player.FOOD_MAX_POINT) : Limit;
    public override string Preview(Option action) => "";
    public override string Execute(Option action, long? amount)
    {
        if (!Cheats || !Ready || !action.Available || BaseScreen() != nameof(GameForm) ||
            AppData.GetInstance() is not { } app || !Owns(app)) return "当前经营会话不可用";
        if (action != setMoney && action != setFood) return "当前操作不可用";
        if (amount is not long value || value < 0 || value > Maximum(action)) return "数值超出当前上限";
        if (action == setMoney) { app.player_.money_ = value; Balance = value; }
        else app.player_.foodPoint_ = (int)value;
        return $"当前{action.Label[2..]} {value:N0}";
    }
    private void Install()
    {
        Option[] all = Items.ToArray();
        Bind(typeof(AppData), nameof(AppData.LoadGame), nameof(Leave), false, all, [typeof(int), typeof(bool)]);
        Bind(typeof(AppData), nameof(AppData.NewGame), nameof(Leave), false, all, [typeof(int), typeof(string)]);
        Bind(typeof(TitleForm), nameof(TitleForm.Init), nameof(Leave), false, all, Type.EmptyTypes);
        Bind(typeof(Player), nameof(Player.AddMoney), nameof(Money), false, [income, keepMoney], [typeof(int), typeof(long)]);
        Bind(typeof(Player), nameof(Player.AddFood), nameof(Food), false, [food, keepFood], [typeof(int)]);
        Bind(typeof(Player), nameof(Player.AddKairoExp), nameof(Experience), false, [experience], [typeof(int), typeof(int)]);
        Bind(typeof(Player), nameof(Player.GetAttack), nameof(Attack), true, [attack], Type.EmptyTypes);
        Bind(typeof(Player), nameof(Player.GetSpeed), nameof(Speed), true, [speed], Type.EmptyTypes);
        Bind(typeof(Item), nameof(Item.AddNum), nameof(ItemGain), false, [items, keepItems], [typeof(int)]);
        Bind(typeof(kairo.unity.form.FormManagerBase), "GetTargetFps", nameof(FrameRate), true, [gear], Type.EmptyTypes);
    }
    private static long Scale(long value, int factor, long cap) => value > cap / factor ? cap : value * factor;
    private static void Money(Player __instance, ref long __1)
    {
        if (Live is not { } g || !g.Owns(__instance)) return;
        if (__1 > 0 && g.income.Enabled) __1 = Scale(__1, g.income.Value, long.MaxValue / 2);
        else if (__1 < 0 && g.keepMoney.Enabled) __1 = 0;
    }
    private static void Food(Player __instance, ref int __0)
    {
        if (Live is not { } g || !g.Owns(__instance)) return;
        if (__0 > 0 && g.food.Enabled) __0 = (int)Scale(__0, g.food.Value, int.MaxValue / 2);
        else if (__0 < 0 && g.keepFood.Enabled) __0 = 0;
    }
    private static void Experience(Player __instance, int __0, ref int __1)
    {
        if (__1 > 0 && Live is { } g && g.experience.Enabled && g.Owns(__instance))
            __1 = (int)Scale(__1, g.experience.Value, int.MaxValue / 2);
    }
    private static void Attack(Player __instance, ref int __result)
    {
        if (__result > 0 && Live is { } g && g.attack.Enabled && g.Owns(__instance))
            __result = (int)Scale(__result, g.attack.Value, int.MaxValue / 2);
    }
    private static void Speed(Player __instance, ref int __result)
    {
        if (__result > 0 && Live is { } g && g.speed.Enabled && g.Owns(__instance))
            __result = (int)Scale(__result, g.speed.Value, int.MaxValue / 2);
    }
    private static void ItemGain(Item __instance, ref int __0)
    {
        if (Live is not { } g || !(g.items.Enabled || g.keepItems.Enabled) || !g.Owns(__instance)) return;
        if (__0 > 0 && g.items.Enabled) __0 = (int)Scale(__0, g.items.Value, int.MaxValue / 2);
        else if (__0 < 0 && g.keepItems.Enabled) __0 = 0;
    }
}
