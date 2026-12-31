using data;
using form;
using game;
using HarmonyLib;
using kairo.framework.savedata;
using map;
using savedata;
using ui;
using static KairoMods.ControlKind;
using GameForm = form.GameForm;

namespace KairoMods;

internal sealed partial class Gameplay : Controls
{
    private static Option Boost(string name, int normal = 1, int max = 100) =>
        new(name, $"放大正向增量，可输入 1 至 {max} 倍", Factor, max) { NormalMax = normal };
    private static Option Toggle(string name, string hint) => new(name, hint, Switch);

    private sealed class Wallet(string name, int normal)
    {
        public readonly Option Gain = Boost(name + "获得", normal);
        public readonly Option Keep = Toggle(name + "不减", "支付时保留余额，仍需满足原有条件");
        public readonly Option Set = new("设置" + name, "输入新的余额", Amount);
    }

    private readonly Wallet money = new("金钱", 2), points = new("点数", 2);
    private readonly Option fans = new("增加粉丝", "调用游戏原生粉丝增加流程", Amount);
    private readonly Option freeBuild = Toggle("免费建造", "冰场、设施与冰道免金钱，保留原有建造条件");
    private readonly Option freeHire = Toggle("免费招募", "免除招募费用，保留招募条件");
    private readonly Option freeStudy = Toggle("免费研究", "免除已解锁研究的金钱费用");
    private readonly Option freeTraining = Toggle("免费训练", "免除员工训练金钱费用");
    private readonly Option freeTechnique = Toggle("免费技巧提升", "免除花样技巧升级与技巧栏位费用");
    private readonly Option freeContest = Toggle("免费比赛报名", "免除已解锁比赛的报名费");
    private readonly Option workerSpeed = Boost("员工移速", 2, 5);
    private readonly Option skateSpeed = Boost("滑冰速度", 2, 5);
    private readonly Option staminaRecovery = Boost("滑冰体力恢复", 2, 100);
    private readonly Option contestStamina = Toggle("比赛体力不减", "比赛表演期间保留体力");
    private readonly Option contestScore = Boost("比赛得分", 1, 100);
    private readonly Option gear = Boost("游戏速率", 1, 5);

    public override Group Normal { get; }
    public override Group[] Groups { get; }
    private static Gameplay? active;
    private static Gameplay? Live => active is { Ready: true } game ? game : null;
    private readonly Harmony hooks;
    private readonly Action<string> warn;
    private bool installed, failed;
    private IntPtr owner, form, save;

    [ThreadStatic] private static int buildDepth, hireDepth, studyDepth, trainingDepth, techniqueDepth, contestDepth;
    private const long BalanceLimit = 999_999_999_999L;
    private const int FanLimit = 100_000_000;

    public Gameplay(Harmony hooks, Action<string> warn)
    {
        this.hooks = hooks;
        this.warn = warn;
        Normal = new("", money.Gain, points.Gain, workerSpeed, skateSpeed, staminaRecovery)
        {
            ShowZoom = true
        };
        Groups =
        [
            new("资金与粉丝", money.Keep, money.Gain, money.Set, points.Keep, points.Gain, points.Set, fans),
            new("冰场经营", freeBuild, freeHire, freeStudy, freeTraining),
            new("技巧与比赛", freeTechnique, freeContest, contestStamina, contestScore),
            new("滑冰与速率", workerSpeed, skateSpeed, staminaRecovery, gear) { ShowZoom = true }
        ];
        SetCheats(false);
    }

    private void Bind(Type type, string method, string patch, bool after, Option[] affected,
        Type[]? arguments = null)
    {
        try
        {
            var original = AccessTools.Method(type, method, arguments) ??
                throw new MissingMethodException(type.FullName, method);
            var handler = new HarmonyMethod(typeof(Gameplay), patch);
            hooks.Patch(original, prefix: after ? null : handler, postfix: after ? handler : null);
        }
        catch (Exception ex)
        {
            foreach (var option in affected) option.Available = false;
            warn($"{type.Name}.{method} 无法启用：{ex}");
        }
    }

    private void Scope(Type type, string method, string before, string after, Option option,
        Type[]? arguments = null)
    {
        try
        {
            var original = AccessTools.Method(type, method, arguments) ??
                throw new MissingMethodException(type.FullName, method);
            hooks.Patch(original,
                prefix: new HarmonyMethod(typeof(Gameplay), before),
                finalizer: new HarmonyMethod(typeof(Gameplay), after));
        }
        catch (Exception ex)
        {
            option.Available = false;
            warn($"{type.Name}.{method} 无法启用：{ex}");
        }
    }

    private void ScopeSubFormAction(int closure, int action, string before, string after, Option option)
    {
        try
        {
            var nested = typeof(SubForm).GetNestedTypes(AccessTools.all)
                .SingleOrDefault(type => type.Name.EndsWith($"DisplayClass216_{closure}", StringComparison.Ordinal))
                ?? throw new MissingMemberException(typeof(SubForm).FullName, $"DisplayClass216_{closure}");
            var original = AccessTools.GetDeclaredMethods(nested)
                .SingleOrDefault(method => method.Name.EndsWith($"b__{action}", StringComparison.Ordinal))
                ?? throw new MissingMethodException(nested.FullName, $"b__{action}");
            hooks.Patch(original,
                prefix: new HarmonyMethod(typeof(Gameplay), before),
                finalizer: new HarmonyMethod(typeof(Gameplay), after));
        }
        catch (Exception ex)
        {
            option.Available = false;
            warn($"SubForm 操作 {closure}/{action} 无法启用：{ex}");
        }
    }

    public override void Refresh()
    {
        try
        {
            var app = BaseScreen() == nameof(GameForm) ? AppData.GetInstance() : null;
            var values = app?.save_?.lngs;
            int moneyIndex = SaveData.SAVEL_MONEY, pointIndex = SaveData.SAVEL_POINT;
            if (app?.frmGame_ == null || app.map_ == null || values == null ||
                moneyIndex < 0 || moneyIndex >= values.Length || pointIndex < 0 || pointIndex >= values.Length)
            {
                if (Ready) Leave();
                Status = "进入冰场经营画面后可用";
                return;
            }

            if (!installed)
            {
                active = this;
                Install();
                installed = true;
            }
            if (owner != app.Pointer || form != app.frmGame_.Pointer || save != app.save_.Pointer)
            {
                Reset();
                Session++;
                (owner, form, save) = (app.Pointer, app.frmGame_.Pointer, app.save_.Pointer);
            }

            long balance = values[moneyIndex];
            long point = values[pointIndex];
            Balance = balance;
            Limit = BalanceLimit;
            Status = $"金钱 {balance:N0} · 点数 {point:N0}";
            Ready = true;
            failed = false;
        }
        catch (Exception ex)
        {
            if (Ready) Leave();
            Status = "暂时无法读取冰场经营数据";
            if (!failed) warn(ex.ToString());
            failed = true;
        }
    }

    private bool Owns(AppData? app) => app != null && app.Pointer == owner &&
        app.frmGame_?.Pointer == form && app.save_?.Pointer == save;

    private bool Owns(GameMap? map) => map != null && AppData.GetInstance() is { } app &&
        Owns(app) && app.map_?.Pointer == map.Pointer;

    public static void Detach() => active = null;

    private static void Leave()
    {
        if (active is not { } game) return;
        game.Ready = false;
        game.Session++;
        game.Reset();
        game.owner = IntPtr.Zero;
        game.form = IntPtr.Zero;
        game.save = IntPtr.Zero;
    }

    private void Install()
    {
        Bind(typeof(KfSaveManager), nameof(KfSaveManager.LoadGame), nameof(Leave), false, Items.ToArray());
        Bind(typeof(KfSaveManager), nameof(KfSaveManager.NewGame), nameof(Leave), false, Items.ToArray());
        Bind(typeof(TitleForm), nameof(TitleForm.Init), nameof(Leave), false, []);

        Bind(typeof(AppData), nameof(AppData.AddMoney), nameof(AddMoney), false, [money.Gain]);
        Bind(typeof(AppData), nameof(AppData.SubMoney), nameof(SubMoney), false,
            [money.Keep, freeBuild, freeHire, freeStudy, freeTraining, freeContest]);
        Bind(typeof(AppData), nameof(AppData.CheckMoney), nameof(CheckMoney), false,
            [freeBuild, freeHire, freeStudy, freeTraining, freeContest]);
        Bind(typeof(AppData), nameof(AppData.AddPoint), nameof(AddPoint), false, [points.Gain]);
        Bind(typeof(AppData), nameof(AppData.SubPoint), nameof(SubPoint), false, [points.Keep, freeTechnique]);
        Bind(typeof(AppData), nameof(AppData.CheckPoint), nameof(CheckPoint), false, [freeTechnique]);

        Scope(typeof(GameMap), nameof(GameMap.BuildArea), nameof(BeginBuild), nameof(EndBuild), freeBuild);
        Scope(typeof(GameMap), nameof(GameMap.BuildEnvFac), nameof(BeginBuild), nameof(EndBuild), freeBuild);
        Scope(typeof(GameMap), nameof(GameMap.BuildLink), nameof(BeginBuild), nameof(EndBuild), freeBuild);
        Scope(typeof(AppData), nameof(AppData.StartJobOffer), nameof(BeginHireApp), nameof(EndHire), freeHire);
        ScopeSubFormAction(2, 7, nameof(BeginHireUi), nameof(EndHire), freeHire);
        ScopeSubFormAction(4, 10, nameof(BeginStudy), nameof(EndStudy), freeStudy);
        ScopeSubFormAction(8, 18, nameof(BeginTraining), nameof(EndTraining), freeTraining);
        ScopeSubFormAction(6, 14, nameof(BeginTechnique), nameof(EndTechnique), freeTechnique);
        ScopeSubFormAction(7, 17, nameof(BeginTechnique), nameof(EndTechnique), freeTechnique);
        ScopeSubFormAction(5, 12, nameof(BeginContest), nameof(EndContest), freeContest);

        Bind(typeof(Human), nameof(Human.GetMoveSpeed), nameof(MoveSpeed), true, [workerSpeed]);
        Bind(typeof(Human), nameof(Human.GetSkateSpeedMax), nameof(SkateSpeed), true, [skateSpeed]);
        Bind(typeof(Human), nameof(Human.AddStaminaPoint), nameof(RecoverStamina), false, [staminaRecovery]);
        Bind(typeof(SkateIceShowEvent), nameof(SkateIceShowEvent.SubStamina), nameof(ContestStamina), false,
            [contestStamina]);
        Bind(typeof(SkateIceShowEvent), nameof(SkateIceShowEvent.AddScoreEffect), nameof(ContestScore), false,
            [contestScore]);
        Bind(typeof(kairo.unity.form.FormManagerBase), "GetTargetFps", nameof(FrameRate), true, [gear]);
    }

    private static bool SessionLive(Gameplay game, AppData app) => game.Ready && game.Owns(app);

    private static void BeginBuild(GameMap __instance, out bool __state)
    {
        __state = Live is { } game && game.freeBuild.Enabled && game.Owns(__instance);
        if (__state) buildDepth++;
    }

    private static void EndBuild(bool __state) { if (__state) buildDepth--; }

    private static void BeginHireApp(AppData __instance, out bool __state)
    {
        __state = Live is { } game && game.freeHire.Enabled && SessionLive(game, __instance);
        if (__state) hireDepth++;
    }

    private static void BeginHireUi(out bool __state)
    {
        __state = Live is { } game && game.freeHire.Enabled && AppData.GetInstance() is { } app &&
            SessionLive(game, app);
        if (__state) hireDepth++;
    }

    private static void EndHire(bool __state) { if (__state) hireDepth--; }

    private static void BeginStudy(out bool __state)
    {
        __state = Live is { } game && game.freeStudy.Enabled && AppData.GetInstance() is { } app &&
            SessionLive(game, app);
        if (__state) studyDepth++;
    }

    private static void EndStudy(bool __state) { if (__state) studyDepth--; }

    private static void BeginTraining(out bool __state)
    {
        __state = Live is { } game && game.freeTraining.Enabled && AppData.GetInstance() is { } app &&
            SessionLive(game, app);
        if (__state) trainingDepth++;
    }

    private static void EndTraining(bool __state) { if (__state) trainingDepth--; }

    private static void BeginTechnique(out bool __state)
    {
        __state = Live is { } game && game.freeTechnique.Enabled && AppData.GetInstance() is { } app &&
            SessionLive(game, app);
        if (__state) techniqueDepth++;
    }

    private static void EndTechnique(bool __state) { if (__state) techniqueDepth--; }

    private static void BeginContest(out bool __state)
    {
        __state = Live is { } game && game.freeContest.Enabled && AppData.GetInstance() is { } app &&
            SessionLive(game, app);
        if (__state) contestDepth++;
    }

    private static void EndContest(bool __state) { if (__state) contestDepth--; }
}
