using game;
using HarmonyLib;
using match;
using ui;
using GameForm = form.GameForm;

namespace KairoMods;

internal sealed partial class Gameplay : Controls
{
    private static Option Boost(string label, int normal = 1, int max = 100) =>
        new(label, $"可输入 1 至 {max} 倍", ControlKind.Factor, max) { NormalMax = normal };
    private static Option Toggle(string label, string hint) => new(label, hint, ControlKind.Switch);
    private readonly Option income = Boost("资金收入", 2);
    private readonly Option keepMoney = Toggle("资金不减", "保留现有资金，原有交易条件仍需满足");
    private readonly Option setMoney = new("设置资金", "输入新的资金余额", ControlKind.Amount);
    private readonly Option smileGain = Boost("笑容点获得", 2);
    private readonly Option keepSmile = Toggle("笑容点不减", "消费后保留现有笑容点");
    private readonly Option setSmile = new("设置笑容点", "输入新的笑容点余额", ControlKind.Amount);
    private readonly Option training = Boost("拳手训练经验", 2);
    private readonly Option motivation = Boost("拳手干劲获得", 2);
    private readonly Option walk = Boost("拳手移动速度", 3, 5);
    private readonly Option keepHealth = Toggle("拳手健康不减", "仅保留拳馆成员的健康");
    private readonly Option keepEnergy = Toggle("拳手体力不减", "仅保留拳馆成员的体力");
    private readonly Option fightHealth = Toggle("我方比赛耐久不减", "仅作用于我方参赛拳手");
    private readonly Option fightEnergy = Toggle("我方比赛体力不减", "仅作用于我方参赛拳手");
    private readonly Option gear = Boost("游戏速率", 1, 5);
    private const long MoneyLimit = 999_999_999_999L;
    private const int PointLimit = 999_999_999;
    private readonly Harmony hooks;
    private readonly Action<string> warn;
    private static Gameplay? active;
    private static Gameplay? Live => active is { Ready: true, ioDepth: 0 } g ? g : null;
    private bool installed, failed, editing, prepared;
    private int ioDepth;
    private float rosterFrame = -1;
    private readonly HashSet<IntPtr> roster = new();
    private readonly HashSet<data.CharaData.ID> boxerIds = new();
    private IntPtr owner, form, save, company;
    private int slot = -1;
    public override Group Normal { get; }
    public override Group[] Groups { get; }

    public Gameplay(Harmony hooks, Action<string> warn)
    {
        this.hooks = hooks; this.warn = warn;
        Normal = new("", income, smileGain, training, motivation, walk) { ShowZoom = true };
        Groups = [
            new("资金与笑容点", income, keepMoney, setMoney, smileGain, keepSmile, setSmile),
            new("拳馆与训练", training, motivation, walk, keepHealth, keepEnergy),
            new("拳击比赛", fightHealth, fightEnergy),
            new("速率与缩放", gear) { ShowZoom = true }
        ];
        SetCheats(false);
    }

    private void Bind(Type type, string method, string patch, bool after, Option[] affected, Type[]? args = null)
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

    private void Install()
    {
        var all = Items.ToArray();
        Bind(typeof(GameForm), nameof(GameForm.InitGame), nameof(Leave), false, all, []);
        Bind(typeof(GameForm), nameof(GameForm.NewGame), nameof(Leave), false, all, [typeof(form.SubFormNewGameSub), typeof(ClearData)]);
        Bind(typeof(savedata.SaveManager), nameof(savedata.SaveManager.OnLoadGame), nameof(Leave), false, all, []);
        try
        {
            var target = AccessTools.Method(typeof(GameForm), nameof(GameForm.SaveOrLoad), [typeof(Il2CppSystem.IDisposable)])
                ?? throw new MissingMethodException(nameof(GameForm.SaveOrLoad));
            hooks.Patch(target, prefix: new HarmonyMethod(typeof(Gameplay), nameof(BeginTransfer)),
                finalizer: new HarmonyMethod(typeof(Gameplay), nameof(EndTransfer)));
        }
        catch (Exception ex)
        {
            foreach (var option in all) option.Available = false;
            warn($"存档传输保护无法启用：{ex}");
        }
        Bind(typeof(global::form.TitleForm), nameof(global::form.TitleForm.Init), nameof(Leave), false, all, []);
        Bind(typeof(OwnCompany), "set_Money", nameof(Money), false, [income, keepMoney], [typeof(long)]);
        Bind(typeof(OwnCompany), "set_SmilePoint", nameof(Smile), false, [smileGain, keepSmile], [typeof(int)]);
        Bind(typeof(CharaBoxer), nameof(CharaBoxer.AddParamExp), nameof(Training), false, [training], [typeof(ext.util.EnumData.BOXER_PARAM), typeof(float)]);
        Bind(typeof(CharaBoxer), nameof(CharaBoxer.AddMotivationPoint), nameof(Motivation), false, [motivation], [typeof(int)]);
        Bind(typeof(Chara), "UpdateWalk", nameof(Walk), false, [walk], [typeof(int)]);
        Bind(typeof(CharaBoxer), nameof(CharaBoxer.AddNowHp), nameof(Health), false, [keepHealth], [typeof(float)]);
        Bind(typeof(CharaBoxer), nameof(CharaBoxer.AddNowStamina), nameof(Energy), false, [keepEnergy], [typeof(float)]);
        Bind(typeof(MatchFighter), nameof(MatchFighter.AddTough), nameof(FightHealth), false, [fightHealth], [typeof(float), typeof(bool)]);
        Bind(typeof(MatchFighter), nameof(MatchFighter.AddStamina), nameof(FightEnergy), false, [fightEnergy], [typeof(float), typeof(bool)]);
        Bind(typeof(kairo.unity.form.FormManagerBase), "GetTargetFps", nameof(FrameRate), true, [gear]);
    }

    private static void BeginTransfer() { if (active is { } g) g.ioDepth++; }
    private static Exception? EndTransfer(Exception? __exception)
    {
        if (active is { } g && g.ioDepth > 0) g.ioDepth--;
        return __exception;
    }
    public static void Detach() => active = null;
    private static void Leave()
    {
        if (active is not { } g) return;
        g.Ready = false; g.Session++; g.Reset();
        g.owner = g.form = g.save = g.company = IntPtr.Zero; g.slot = -1;
        g.rosterFrame = -1; g.roster.Clear(); g.boxerIds.Clear();
    }
    public override void Prepare()
    {
        if (prepared || BaseScreen() == null) return;
        try
        {
            var system = AppData.GetInstance()?.sysSave_;
            if (system == null) return;
            if (!savedata.SystemData.Get(savedata.SystemData.FLAG.OPEN_HIGHSPEED))
                savedata.SystemData.Set(savedata.SystemData.FLAG.OPEN_HIGHSPEED, true);
            prepared = true;
        }
        catch (Exception ex) { prepared = true; warn($"原生高速选项不可用：{ex}"); }
    }
    public override void Refresh()
    {
        try
        {
            var app = BaseScreen() == nameof(GameForm) ? AppData.GetInstance() : null;
            var current = app?.save_;
            var own = app?.frmGame_ != null && current != null ? OwnCompany.GetInstance() : null;
            if (app == null || app.frmGame_ == null || current == null || own == null)
            {
                if (Ready) Leave();
                Status = "进入拳馆经营画面后可用"; return;
            }
            if (!installed) { active = this; Install(); installed = true; }
            int nowSlot = (int)AppData.currentSaveSlot_;
            if (owner != app.Pointer || form != app.frmGame_.Pointer || save != current.Pointer || company != own.Pointer || slot != nowSlot)
            {
                Reset(); Session++; rosterFrame = -1; roster.Clear(); boxerIds.Clear();
                (owner, form, save, company, slot) = (app.Pointer, app.frmGame_.Pointer, current.Pointer, own.Pointer, nowSlot);
            }
            Balance = own.Money; Limit = Math.Max(Balance, MoneyLimit);
            Status = $"资金   {Balance:N0}";
            Ready = true; failed = false;
        }
        catch (Exception ex)
        {
            if (Ready) Leave(); Status = "暂时无法读取拳馆数据";
            if (!failed) warn(ex.ToString()); failed = true;
        }
    }
    private bool Owns(OwnCompany? own) => own != null && own.Pointer == company &&
        AppData.GetInstance() is { } app && app.Pointer == owner && app.save_?.Pointer == save &&
        app.frmGame_?.Pointer == form && (int)AppData.currentSaveSlot_ == slot;
    private bool UpdateRoster()
    {
        if (!Owns(OwnCompany.GetInstance())) return false;
        float frame = UnityEngine.Time.unscaledTime;
        if (rosterFrame == frame) return true;
        roster.Clear(); boxerIds.Clear(); rosterFrame = -1;
        if (ManagerChara.GetInstance(false) is not { } manager) return false;
        var boxers = manager.GetListCharaBoxer();
        for (int i = 0; boxers != null && i < boxers.Count; i++)
            if (boxers[i] is { } boxer) { roster.Add(boxer.Pointer); boxerIds.Add(boxer.CharaId); }
        var trainers = manager.GetListCharaTrainer();
        for (int i = 0; trainers != null && i < trainers.Count; i++)
            if (trainers[i] is { } trainer) roster.Add(trainer.Pointer);
        rosterFrame = frame;
        return true;
    }
    private bool Owns(Chara? chara) => chara != null && UpdateRoster() && roster.Contains(chara.Pointer);
    private bool Owns(MatchFighter fighter) => !fighter.IsEnemy && UpdateRoster() && boxerIds.Contains(fighter.CharaId);
    public override long Current(Option option) => Ready && OwnCompany.GetInstance() is { } own && Owns(own) ?
        option == setMoney ? own.Money : option == setSmile ? own.SmilePoint : 0 : 0;
    public override long Maximum(Option option) => option == setMoney ? Math.Max(Current(option), MoneyLimit) :
        option == setSmile ? Math.Max(Current(option), PointLimit) : 0;
    public override string Preview(Option action) => "";
    public override string Execute(Option action, long? amount)
    {
        if (!Cheats || !Ready || ioDepth != 0 || !action.Available || BaseScreen() != nameof(GameForm) ||
            OwnCompany.GetInstance() is not { } own || !Owns(own)) return "当前拳馆会话不可用";
        if (amount is not long value || value < 0 || value > Maximum(action)) return "数值超出当前上限";
        editing = true;
        try
        {
            if (action == setMoney) own.Money = value;
            else if (action == setSmile) own.SmilePoint = (int)value;
            else return "当前操作不可用";
        }
        finally { editing = false; }
        return $"当前{action.Label[2..]}   {Current(action):N0}";
    }
    private static long Scale(long value, int factor, long cap) => value <= 0 ? value : value > cap / factor ? cap : value * factor;
    private static void Money(OwnCompany __instance, ref long __0)
    {
        if (Live is not { } g || g.editing || !g.Owns(__instance)) return;
        long old = __instance.Money;
        if (__0 < old && g.keepMoney.Enabled) __0 = old;
        else if (__0 > old && old >= 0 && old < MoneyLimit && __0 - old < MoneyLimit - old && g.income.Enabled)
            __0 = old + Scale(__0 - old, g.income.Value, MoneyLimit - old);
    }
    private static void Smile(OwnCompany __instance, ref int __0)
    {
        if (Live is not { } g || g.editing || !g.Owns(__instance)) return;
        int old = __instance.SmilePoint;
        if (__0 < old && g.keepSmile.Enabled) __0 = old;
        else if (__0 > old && old >= 0 && old < PointLimit && (long)__0 - old < PointLimit - old && g.smileGain.Enabled)
            __0 = old + (int)Scale((long)__0 - old, g.smileGain.Value, PointLimit - old);
    }
    private static void Training(CharaBoxer __instance, ref float __1)
    { if (__1 > 0 && Live is { } g && g.training.Enabled && g.Owns(__instance)) __1 = Math.Min(__1 * g.training.Value, 1_000_000f); }
    private static void Motivation(CharaBoxer __instance, ref int __0)
    { if (__0 > 0 && Live is { } g && g.motivation.Enabled && g.Owns(__instance)) __0 = (int)Scale(__0, g.motivation.Value, int.MaxValue / 2); }
    private static void Walk(Chara __instance, ref int __0)
    { if (__0 > 0 && Live is { } g && g.walk.Enabled && g.Owns(__instance)) __0 = (int)Scale(__0, g.walk.Value, int.MaxValue / 2); }
    private static void Health(CharaBoxer __instance, ref float __0)
    { if (__0 < 0 && Live is { } g && g.keepHealth.Enabled && g.Owns(__instance)) __0 = 0; }
    private static void Energy(CharaBoxer __instance, ref float __0)
    { if (__0 < 0 && Live is { } g && g.keepEnergy.Enabled && g.Owns(__instance)) __0 = 0; }
    private static void FightHealth(MatchFighter __instance, ref float __0)
    { if (__0 < 0 && Live is { } g && g.fightHealth.Enabled && g.Owns(__instance)) __0 = 0; }
    private static void FightEnergy(MatchFighter __instance, ref float __0)
    { if (__0 < 0 && Live is { } g && g.fightEnergy.Enabled && g.Owns(__instance)) __0 = 0; }
}







