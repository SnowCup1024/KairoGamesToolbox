using data;
using form;
using game;
using HarmonyLib;
using main;
using map;
using savedata;
using static KairoMods.ControlKind;
using GameForm = form.GameForm;

namespace KairoMods;

internal static class GameInfo
{
    public const string Id = "snowcup.kairomods.convenience";
    public const string Process = "KairoGames.exe";
    public const string Title = "便利店开业日记";
    public const int Height = 920;
}

internal sealed partial class Gameplay : Controls
{
    private static Option Boost(string label, int normal = 1, int max = 100) =>
        new(label, $"只放大正向增量，可输入 1 至 {max} 倍", Factor, max) { NormalMax = normal };
    private static Option Toggle(string label, string hint) => new(label, hint, Switch);

    private readonly Option income = Boost("营业收入倍率", 2);
    private readonly Option kPointGain = Boost("町点获得倍率", 2);
    private readonly Option ideaGain = Boost("经营灵感倍率", 2);
    private readonly Option knowledgeGain = Boost("经营知识倍率", 2);

    private readonly Option keepMoney = Toggle("金钱不减", "支出时保留余额，仍由游戏检查原有条件");
    private readonly Option setMoney = new("设置金钱", "输入新的金钱余额", Amount);
    private readonly Option keepKPoints = Toggle("町点不减", "支出时保留余额，仍由游戏检查原有条件");
    private readonly Option setKPoints = new("设置町点", "输入新的町点余额", Amount);
    private readonly Option keepIdeas = Toggle("灵感不减", "支出时保留余额，仍由游戏检查原有条件");
    private readonly Option setIdeas = new("设置灵感", "输入新的灵感余额", Amount);
    private readonly Option keepKnowledge = Toggle("经营知识不减", "支出时保留余额，仍由游戏检查原有条件");
    private readonly Option setKnowledge = new("设置经营知识", "输入新的经营知识余额", Amount);

    private readonly Option freeBuild = Toggle("设施建造免费", "免除便利店设施建造费用");
    private readonly Option freeArea = Toggle("店铺扩建免费", "免除新店铺区域的开拓费用");
    private readonly Option freeRestock = Toggle("商品进货免费", "免除货架补货的商品采购费");
    private readonly Option freeUpkeep = Toggle("免设施维护费", "免除已建成设施的维护费");
    private readonly Option shelfCapacity = Boost("货架容量倍率", 1, 20);
    private readonly Option staffExperience = Boost("员工经验倍率", 1, 20);
    private readonly Option keepStaffStamina = Toggle("员工体力不减", "员工消耗体力时保留当前体力");
    private readonly Option freeSalary = Toggle("员工工资免除", "免除员工工资费用");
    private readonly Option gear = Boost("游戏速率", 1, 5);

    public override Group Normal { get; }
    public override Group[] Groups { get; }

    private static Gameplay? active;
    private static Gameplay? Live => active is { Ready: true } g ? g : null;
    private readonly Harmony hooks;
    private readonly Action<string> warn;
    private bool installed, failed, prepared;
    private IntPtr owner, form, save;
    private int slot = -1;

    private const long BalanceLimit = 999_999_999_999L;

    public Gameplay(Harmony hooks, Action<string> warn)
    {
        this.hooks = hooks;
        this.warn = warn;
        Normal = new("", income, kPointGain, ideaGain, knowledgeGain) { ShowZoom = true };
        Groups =
        [
            new("资金与店铺", keepMoney, income, setMoney, freeBuild, freeArea, freeRestock, freeUpkeep),
            new("经营资源", keepKPoints, kPointGain, setKPoints, keepIdeas, ideaGain, setIdeas,
                keepKnowledge, knowledgeGain, setKnowledge),
            new("货架与员工", shelfCapacity, staffExperience, keepStaffStamina, freeSalary),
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
        catch (Exception ex)
        {
            prepared = true;
            warn($"原生游戏速率选项不可用：{ex}");
        }
    }

    private void Bind(Type type, string method, string patch, bool after, Option[] affected,
        Type[]? arguments = null)
    {
        try
        {
            var original = AccessTools.Method(type, method, arguments) ??
                throw new MissingMethodException(type.Name, method);
            var handler = new HarmonyMethod(typeof(Gameplay), patch);
            hooks.Patch(original, prefix: after ? null : handler, postfix: after ? handler : null);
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
            var balances = app?.save_?.lngs;
            int[] walletIndices = [SaveData.SAVEL_MONEY, SaveData.SAVEL_KPOINT, SaveData.SAVEL_IDEA,
                SaveData.SAVEL_KNOWLEDGE];
            if (app?.frmGame_ == null || balances == null || walletIndices.Any(index =>
                    index < 0 || index >= balances.Length || balances[index] == null))
            {
                if (Ready) Leave();
                Status = "进入便利店经营画面后可用";
                return;
            }

            if (!installed)
            {
                active = this;
                Install();
                installed = true;
            }

            int currentSlot = AppData.CurrentSaveSlot;
            if (owner != app.Pointer || form != app.frmGame_.Pointer || save != app.save_!.Pointer ||
                slot != currentSlot)
            {
                Reset();
                Session++;
                (owner, form, save, slot) = (app.Pointer, app.frmGame_.Pointer, app.save_.Pointer, currentSlot);
            }

            Balance = balances[SaveData.SAVEL_MONEY].Value;
            Status = $"金钱 {Balance:N0}  ·  町点 {balances[SaveData.SAVEL_KPOINT].Value:N0}";
            Ready = true;
            failed = false;
        }
        catch (Exception ex)
        {
            if (Ready) Leave();
            Status = "暂时无法读取便利店数据";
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
        (g.owner, g.form, g.save, g.slot) = (IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, -1);
    }

    private bool Owns(AppData? app) => app != null && app.Pointer == owner &&
        app.save_?.Pointer == save && app.frmGame_?.Pointer == form && AppData.CurrentSaveSlot == slot;

    private static bool OwnsCurrent(Gameplay g) => AppData.GetInstance() is { } app && g.Owns(app);

    private void Install()
    {
        // These callbacks make same-slot reloads reset active effects before data is replaced.
        Bind(typeof(SaveManager), nameof(SaveManager.OnLoadGame), nameof(Leave), false, Items.ToArray(), Type.EmptyTypes);
        Bind(typeof(SaveManager), nameof(SaveManager.OnNewGame), nameof(Leave), false, Items.ToArray(),
            [typeof(Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<Il2CppSystem.Object>)]);
        Bind(typeof(TitleForm), nameof(TitleForm.Init), nameof(Leave), false, Items.ToArray(), Type.EmptyTypes);

        Bind(typeof(AppData), nameof(AppData.AddMoney), nameof(AddMoney), false,
            [income, keepMoney], [typeof(long), typeof(bool)]);
        Bind(typeof(AppData), nameof(AppData.SubMoney), nameof(SubMoney), false,
            [keepMoney], [typeof(long)]);
        Bind(typeof(AppData), nameof(AppData.AddKPoint), nameof(AddKPoints), false,
            [kPointGain, keepKPoints], [typeof(long), typeof(bool)]);
        Bind(typeof(AppData), nameof(AppData.SubKPoint), nameof(SubKPoints), false,
            [keepKPoints], [typeof(long)]);
        Bind(typeof(AppData), nameof(AppData.AddIdea), nameof(AddIdeas), false,
            [ideaGain, keepIdeas], [typeof(long), typeof(bool)]);
        Bind(typeof(AppData), nameof(AppData.SubIdea), nameof(SubIdeas), false,
            [keepIdeas], [typeof(long)]);
        Bind(typeof(AppData), nameof(AppData.AddKnowledge), nameof(AddKnowledge), false,
            [knowledgeGain, keepKnowledge], [typeof(long)]);
        Bind(typeof(AppData), nameof(AppData.SubKnowledge), nameof(SubKnowledge), false,
            [keepKnowledge], [typeof(long)]);

        Bind(typeof(GameForm), nameof(GameForm.GetBuildPrice), nameof(BuildPrice), true,
            [freeBuild], [typeof(ChipModel)]);
        Bind(typeof(AreaData), nameof(AreaData.GetPrice), nameof(AreaPrice), true,
            [freeArea], [typeof(bool)]);
        Bind(typeof(Building), nameof(Building.GetPurchase), nameof(RestockPrice), true,
            [freeRestock], [typeof(int)]);
        Bind(typeof(Building), nameof(Building.GetUpkeep), nameof(Upkeep), true,
            [freeUpkeep], Type.EmptyTypes);
        Bind(typeof(PlayerData), nameof(PlayerData.GetMaxChipModelStock), nameof(ShelfCapacity), true,
            [shelfCapacity], [typeof(int)]);
        Bind(typeof(Human), nameof(Human.AddExp), nameof(StaffExperienceGain), false,
            [staffExperience], [typeof(int)]);
        Bind(typeof(Human), nameof(Human.SubCurrentStamina), nameof(SpendStaffStamina), false,
            [keepStaffStamina], [typeof(int)]);
        Bind(typeof(ClerkData), nameof(ClerkData.GetSalary), nameof(StaffSalary), true,
            [freeSalary], [typeof(int)]);
        Bind(typeof(kairo.unity.form.FormManagerBase), "GetTargetFps", nameof(FrameRate), true,
            [gear], Type.EmptyTypes);
    }

    private static long Read(AppData app, int index) => app.save_?.lngs is { } values &&
        index >= 0 && index < values.Length && values[index] != null ? values[index].Value : 0;

    private int IndexFor(Option option) => option == setMoney ? SaveData.SAVEL_MONEY :
        option == setKPoints ? SaveData.SAVEL_KPOINT : option == setIdeas ? SaveData.SAVEL_IDEA :
        SaveData.SAVEL_KNOWLEDGE;

    public override long Current(Option option) => Ready && AppData.GetInstance() is { } app && Owns(app) &&
        (option == setMoney || option == setKPoints || option == setIdeas || option == setKnowledge)
            ? Read(app, IndexFor(option)) : 0;

    public override long Maximum(Option option) => BalanceLimit;
    public override string Preview(Option action) => "";

    public override string Execute(Option action, long? amount)
    {
        if (!Cheats || !Ready || !action.Available || BaseScreen() != nameof(GameForm) ||
            AppData.GetInstance() is not { } app || !Owns(app) || app.save_?.lngs is not { } balances)
            return "当前便利店会话不可用";
        if (action != setMoney && action != setKPoints && action != setIdeas && action != setKnowledge)
            return "当前操作不可用";
        if (amount is not long value || value < 0 || value > BalanceLimit)
            return "数值超出可输入范围";
        int index = IndexFor(action);
        if (index < 0 || index >= balances.Length || balances[index] == null) return "余额数据不可用";
        balances[index].Value = value;
        if (action == setMoney) Balance = value;
        return $"当前{action.Label[2..]}   {value:N0}";
    }
}
