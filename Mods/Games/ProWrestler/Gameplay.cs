using data;
using form;
using game;
using HarmonyLib;
using main;
using static KairoMods.ControlKind;
using GameForm = form.GameForm;

namespace KairoMods;

internal sealed partial class Gameplay : Controls
{
    private static Option Boost(string name, int normal = 1, int max = 100) =>
        new(name, $"{name} · 输入 1 至 {max} 倍", Factor, max) { NormalMax = normal };

    private static Option Toggle(string name, string hint) => new(name, hint, Switch);

    private readonly Option keepMoney = Toggle("金钱不减", "保留现有余额，仍需满足原有购买条件");
    private readonly Option income = Boost("资金收入", 2);
    private readonly Option setMoney = new("设置资金", "输入新的资金余额", Amount);
    private readonly Option freeTraining = Toggle("免费训练", "免除训练项目的费用");
    private readonly Option parameter = Boost("摔跤手能力成长", 2);
    private readonly Option experience = Boost("摔跤手经验", 2);
    private readonly Option skill = Boost("技能与招式经验", 2);
    private readonly Option popularity = Boost("摔跤手人气", 2);
    private readonly Option voltage = Boost("比赛气势", 2);
    private readonly Option gear = Boost("游戏速率", 1, 5);

    private readonly Harmony hooks;
    private readonly Action<string> warn;
    private static Gameplay? active;
    private static Gameplay? Live => active is { Ready: true } g ? g : null;
    private bool prepared, installed, failed;
    private IntPtr owner, form, save;
    private int slot;

    private const long MoneyLimit = 999_999_999_999L;

    public override Group Normal { get; }
    public override Group[] Groups { get; }

    public Gameplay(Harmony hooks, Action<string> warn)
    {
        this.hooks = hooks;
        this.warn = warn;
        Normal = new("", income, parameter, experience, skill, popularity, voltage) { ShowZoom = true };
        Groups =
        [
            new("资金与训练", keepMoney, income, setMoney, freeTraining),
            new("摔跤手成长", parameter, experience, skill, popularity),
            new("比赛", voltage),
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
            var app = BaseScreen() == nameof(GameForm) ? AppData.GetInstance() : null;
            var balance = app?.save_?.lngs;
            int index = AppData.SAVEL_MONEY;
            if (app?.frmGame_ == null || app.save_ == null || balance == null ||
                index < 0 || index >= balance.Length)
            {
                if (Ready) Leave();
                Status = "进入摔跤经营画面后可用";
                return;
            }

            if (!installed)
            {
                active = this;
                Install();
                installed = true;
            }

            int currentSlot = AppData.currentSaveSlot_;
            if (owner != app.Pointer || form != app.frmGame_.Pointer || save != app.save_.Pointer || slot != currentSlot)
            {
                Reset();
                Session++;
                (owner, form, save, slot) = (app.Pointer, app.frmGame_.Pointer, app.save_.Pointer, currentSlot);
            }

            Balance = balance[index];
            Limit = MoneyLimit;
            Status = $"资金   {Balance:N0}";
            Ready = true;
            failed = false;
        }
        catch (Exception ex)
        {
            if (Ready) Leave();
            Status = "暂时无法读取摔跤经营数据";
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
        g.owner = IntPtr.Zero;
    }

    private bool Owns(AppData? app) => app != null && app.Pointer == owner &&
        app.save_?.Pointer == save && AppData.currentSaveSlot_ == slot;

    private static bool OwnsCharacter(CharacterData character, Gameplay g) =>
        g.Owns(AppData.GetInstance()) && CharacterData.apdat_?.Pointer == g.owner &&
        character.Get_belongOrganizationData(false)?.Is_userData() == true;

    private static bool OwnsTraining(TrainingData training, Gameplay g) =>
        g.Owns(AppData.GetInstance()) && TrainingData.apdat_?.Pointer == g.owner;

    private void Bind(Type type, string method, string patch, bool after,
        Option[] affected, Type[]? arguments = null)
    {
        try
        {
            var original = AccessTools.Method(type, method, arguments) ?? throw new MissingMethodException(type.Name, method);
            var handler = new HarmonyMethod(typeof(Gameplay), patch);
            hooks.Patch(original, prefix: after ? null : handler, postfix: after ? handler : null);
        }
        catch (Exception ex)
        {
            foreach (var option in affected) option.Available = false;
            warn($"{type.Name}.{method} 无法启用：{ex}");
        }
    }

    private void Install()
    {
        Bind(typeof(AppData), nameof(AppData.LoadGame), nameof(Leave), false, Items.ToArray(), [typeof(int), typeof(bool)]);
        Bind(typeof(AppData), nameof(AppData.NewGame), nameof(Leave), false, Items.ToArray(), [typeof(int), typeof(string), typeof(bool)]);
        Bind(typeof(TitleForm), nameof(TitleForm.Init), nameof(Leave), false, []);
        Bind(typeof(AppData), nameof(AppData.Add_money), nameof(AddMoney), false, [income, keepMoney], [typeof(long), typeof(int)]);
        Bind(typeof(AppData), nameof(AppData.Sub_money), nameof(SubMoney), false, [keepMoney], [typeof(int), typeof(int)]);
        Bind(typeof(TrainingData), nameof(TrainingData.Get_cost), nameof(TrainingCost), true, [freeTraining], [typeof(bool)]);
        Bind(typeof(CharacterData), nameof(CharacterData.Add_param), nameof(AddParameter), false, [parameter], [typeof(int), typeof(int), typeof(string)]);
        Bind(typeof(CharacterData), nameof(CharacterData.Add_exp), nameof(AddExperience), false, [experience], [typeof(int), typeof(bool)]);
        Bind(typeof(CharacterData), nameof(CharacterData.Add_skill_exp), nameof(AddSkillExperience), false, [skill], [typeof(int), typeof(int)]);
        Bind(typeof(CharacterData), nameof(CharacterData.Add_attackType_exp), nameof(AddAttackExperience), false, [skill], [typeof(int), typeof(int), typeof(bool)]);
        Bind(typeof(CharacterData), nameof(CharacterData.Add_popular), nameof(AddPopularity), false, [popularity], [typeof(int), typeof(int)]);
        Bind(typeof(MatchManager), nameof(MatchManager.Add_voltageValue), nameof(AddVoltage), false, [voltage], [typeof(int)]);
        Bind(typeof(kairo.unity.form.FormManagerBase), "GetTargetFps", nameof(FrameRate), true, [gear]);
    }
}
