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
    public const string Id = "snowcup.kairomods.pocketacademy3";
    public const string Process = "KairoGames.exe";
    public const string Title = "口袋学院物语3";
    public const int Height = 920;
}

internal sealed partial class Gameplay : Controls
{
    private static Option Boost(string name, int normal = 1, int max = 100) =>
        new(name, $"可输入 1 至 {max} 倍", Factor, max) { NormalMax = normal };
    private static Option Toggle(string name, string hint) => new(name, hint, Switch);
    private readonly Option income = Boost("资金收入", 2);
    private readonly Option points = Boost("学校点数获得", 2);
    private readonly Option walk = Boost("师生移动速度", 3, 5);
    private readonly Option subject = Boost("学生学科成长", 2);
    private readonly Option param = Boost("学生能力成长", 2);
    private readonly Option club = Boost("社团经验获得", 2);
    private readonly Option research = Boost("研究速度", 2, 20);
    private readonly Option freeSalary = Toggle("教师工资免除", "免除在校教师工资");
    private readonly Option keepMoney = Toggle("资金不减", "消费时保留资金，原有购买条件仍需满足");
    private readonly Option setMoney = new("设置资金", "输入新的学校资金", Amount);
    private readonly Option keepPoints = Toggle("学校点数不减", "消费时保留学校点数，原有条件仍需满足");
    private readonly Option freeBuild = Toggle("设施建造免费", "免除设施建造费用");
    private readonly Option gear = Boost("游戏速率", 1, 5);
    private const long MoneyLimit = 999_999_999_999L;
    private static Gameplay? active;
    private static Gameplay? Live => active is { Ready: true } g ? g : null;
    private readonly Harmony hooks;
    private readonly Action<string> warn;
    private bool installed, failed, prepared;
    private IntPtr owner, form, save, map;
    private int slot = -1;
    public override Group Normal { get; }
    public override Group[] Groups { get; }

    public Gameplay(Harmony hooks, Action<string> warn)
    {
        this.hooks = hooks;
        this.warn = warn;
        Normal = new("", income, points, walk, subject, param, club, research) { ShowZoom = true };
        Groups =
        [
            new("学校资金与点数", income, keepMoney, setMoney, points, keepPoints, freeBuild),
            new("师生与社团", walk, subject, param, club, freeSalary),
            new("学校研究", research),
            new("速率与缩放", gear) { ShowZoom = true }
        ];
        SetCheats(false);
    }

    public override void Prepare()
    {
        if (prepared || BaseScreen() == null) return;
        try
        {
            var values = AppData.GetInstance()?.sysSave_?.ints;
            int index = SystemData.SYSSAVEI_OPEN_HIGHSPEED;
            if (values == null || index < 0 || index >= values.Length || values[index] == null) return;
            if (values[index].Value == 0) values[index].Value = 1;
            prepared = true;
        }
        catch (Exception ex) { prepared = true; warn($"原生游戏速率选项不可用：{ex}"); }
    }

    private void Bind(Type type, string name, string patch, bool after, Option[] affected, Type[] args)
    {
        try
        {
            var method = AccessTools.Method(type, name, args) ?? throw new MissingMethodException(type.FullName, name);
            var handler = new HarmonyMethod(typeof(Gameplay), patch);
            hooks.Patch(method, prefix: after ? null : handler, postfix: after ? handler : null);
        }
        catch (Exception ex)
        {
            foreach (var item in affected) item.Available = false;
            warn($"{type.Name}.{name} 无法启用：{ex}");
        }
    }

    private void Install()
    {
        var all = Items.ToArray();
        Bind(typeof(SaveManager), nameof(SaveManager.OnLoadGame), nameof(Leave), false, all, Type.EmptyTypes);
        Bind(typeof(SaveManager), nameof(SaveManager.OnNewGame), nameof(Leave), false, all,
            [typeof(Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<Il2CppSystem.Object>)]);
        Bind(typeof(TitleForm), nameof(TitleForm.Init), nameof(Leave), false, all, Type.EmptyTypes);
        Bind(typeof(AppData), nameof(AppData.AddMoney), nameof(AddMoney), false, [income, keepMoney], [typeof(long), typeof(int)]);
        Bind(typeof(AppData), nameof(AppData.SubMoney), nameof(SubMoney), false, [keepMoney], [typeof(long), typeof(int)]);
        Bind(typeof(AppData), nameof(AppData.AddPoint), nameof(AddPoint), false, [points, keepPoints], [typeof(int), typeof(int)]);
        Bind(typeof(AppData), nameof(AppData.SubPoint), nameof(SubPoint), false, [keepPoints], [typeof(int), typeof(int)]);
        Bind(typeof(GameForm), nameof(GameForm.GetBuildPrice), nameof(BuildPrice), true, [freeBuild], [typeof(ChipModel)]);
        Bind(typeof(Human), nameof(Human.GetMoveSpeed), nameof(Walk), true, [walk], Type.EmptyTypes);
        Bind(typeof(Human), nameof(Human.AddSubject), nameof(Subject), false, [subject], [typeof(int), typeof(int), typeof(bool)]);
        Bind(typeof(Human), nameof(Human.AddParam), nameof(Param), false, [param], [typeof(int), typeof(int), typeof(bool)]);
        Bind(typeof(ClubData), nameof(ClubData.AddExp), nameof(ClubExperience), false, [club], [typeof(int)]);
        Bind(typeof(ResearchData), nameof(ResearchData.GetResearchTime), nameof(ResearchTime), true, [research], Type.EmptyTypes);
        Bind(typeof(Character), nameof(Character.GetPay), nameof(TeacherPay), true, [freeSalary], Type.EmptyTypes);
        Bind(typeof(kairo.unity.form.FormManagerBase), "GetTargetFps", nameof(FrameRate), true, [gear], Type.EmptyTypes);
    }

    public static void Detach() => active = null;
    private static void Leave()
    {
        if (active is not { } g) return;
        g.Ready = false;
        g.Session++;
        g.Reset();
        (g.owner, g.form, g.save, g.map, g.slot) = (IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, -1);
    }

    public override void Refresh()
    {
        try
        {
            var app = BaseScreen() == nameof(GameForm) ? AppData.GetInstance() : null;
            var values = app?.save_?.lngs;
            int index = SaveData.SAVEL_MONEY;
            if (app?.frmGame_ == null || app.map_ == null || values == null || index < 0 || index >= values.Length || values[index] == null)
            {
                if (Ready) Leave();
                Status = "进入学校经营画面后可用";
                return;
            }
            if (!installed) { active = this; Install(); installed = true; }
            int currentSlot = AppData.currentSaveSlot_;
            if (owner != app.Pointer || form != app.frmGame_.Pointer || save != app.save_!.Pointer || map != app.map_.Pointer || slot != currentSlot)
            {
                Reset(); Session++;
                (owner, form, save, map, slot) = (app.Pointer, app.frmGame_.Pointer, app.save_!.Pointer, app.map_.Pointer, currentSlot);
            }
            Balance = values[index].Value;
            Limit = Math.Max(Balance, MoneyLimit);
            Status = $"学校资金   {Balance:N0}";
            Ready = true; failed = false;
        }
        catch (Exception ex)
        {
            if (Ready) Leave();
            Status = "暂时无法读取学校数据";
            if (!failed) warn(ex.ToString());
            failed = true;
        }
    }

    private bool Owns(AppData? app) => app != null && app.Pointer == owner && app.frmGame_?.Pointer == form &&
        app.save_?.Pointer == save && app.map_?.Pointer == map && AppData.currentSaveSlot_ == slot;
    private bool Owns(Human? human, AppData app) => Owns(app) && human != null && human.map_?.Pointer == map &&
        (human.type_ == Human.TYPE_STUDENT || human.type_ == Human.TYPE_TEACHER);
    private bool Owns(ClubData? team, AppData app)
    {
        if (!Owns(app) || team?.students_ is not { } members) return false;
        for (int i = 0; i < members.Count; i++) if (Owns(members[i], app)) return true;
        return false;
    }
    public override long Current(Option option) => option == setMoney && Ready && AppData.GetInstance() is { } app && Owns(app)
        ? app.save_.lngs[SaveData.SAVEL_MONEY].Value : 0;
    public override long Maximum(Option option) => option == setMoney ? Math.Max(Balance, MoneyLimit) : 0;
    public override string Preview(Option action) => "";
    public override string Execute(Option action, long? amount)
    {
        if (!Cheats || !Ready || action != setMoney || !action.Available || BaseScreen() != nameof(GameForm) ||
            AppData.GetInstance() is not { } app || !Owns(app)) return "当前学校会话不可用";
        if (amount is not long value || value < 0 || value > Maximum(action)) return "数值超出可输入范围";
        app.save_.lngs[SaveData.SAVEL_MONEY].Value = value;
        Balance = value;
        return $"当前学校资金   {value:N0}";
    }

    private static int Scale(int value, Option option) => value > 0 && value < int.MaxValue / 2 && option.Enabled
        ? (int)Math.Min(int.MaxValue / 2L, (long)value * option.Value) : value;
    private static void AddMoney(AppData __instance, ref long __0)
    {
        if (Live is not { } g || !g.Owns(__instance)) return;
        if (__0 < 0 && g.keepMoney.Enabled) { __0 = 0; return; }
        if (__0 <= 0 || !g.income.Enabled) return;
        long current = __instance.save_.lngs[SaveData.SAVEL_MONEY].Value;
        if (current < 0 || current >= MoneyLimit) return;
        long room = MoneyLimit - current;
        __0 = __0 > room / g.income.Value ? room : __0 * g.income.Value;
    }
    private static void SubMoney(AppData __instance, ref long __0)
    { if (__0 > 0 && Live is { } g && g.keepMoney.Enabled && g.Owns(__instance)) __0 = 0; }
    private static void AddPoint(AppData __instance, int __0, ref int __1)
    {
        if (Live is not { } g || !g.Owns(__instance)) return;
        if (__1 < 0 && g.keepPoints.Enabled) __1 = 0;
        else __1 = Scale(__1, g.points);
    }
    private static void SubPoint(AppData __instance, int __0, ref int __1)
    { if (__1 > 0 && Live is { } g && g.keepPoints.Enabled && g.Owns(__instance)) __1 = 0; }
    private static void BuildPrice(GameForm __instance, ref int __result)
    { if (__result > 0 && Live is { } g && g.freeBuild.Enabled && __instance.Pointer == g.form && g.Owns(AppData.GetInstance())) __result = 0; }
    private static void Walk(Human __instance, ref float __result)
    { if (__result > 0 && Live is { } g && g.walk.Enabled && AppData.GetInstance() is { } app && g.Owns(__instance, app)) __result *= g.walk.Value; }
    private static void Subject(Human __instance, int __0, ref int __1)
    { if (__instance.type_ == Human.TYPE_STUDENT && Live is { } g && AppData.GetInstance() is { } app && g.Owns(__instance, app)) __1 = Scale(__1, g.subject); }
    private static void Param(Human __instance, int __0, ref int __1)
    { if (__instance.type_ == Human.TYPE_STUDENT && Live is { } g && AppData.GetInstance() is { } app && g.Owns(__instance, app)) __1 = Scale(__1, g.param); }
    private static void ClubExperience(ClubData __instance, ref int __0)
    { if (Live is { } g && AppData.GetInstance() is { } app && g.Owns(__instance, app)) __0 = Scale(__0, g.club); }
    private static void ResearchTime(ref long __result)
    { if (__result > 0 && Live is { } g && g.research.Enabled && g.Owns(AppData.GetInstance())) __result = Math.Max(1, __result / g.research.Value); }
    private static void TeacherPay(Character __instance, ref int __result)
    { if (__result > 0 && __instance.type_ == Character.TYPE_TEACHER && Live is { } g && g.freeSalary.Enabled && AppData.GetInstance() is { } app && g.Owns(__instance.human_, app)) __result = 0; }
}
