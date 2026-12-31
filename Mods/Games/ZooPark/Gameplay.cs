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
        new(name, $"只放大正向增量，可输入 1 至 {max} 倍", Factor, max) { NormalMax = normal };
    private static Option Toggle(string name, string hint) => new(name, hint, Switch);

    private readonly Option moneyGain = Boost("金钱收入", 2);
    private readonly Option researchGain = Boost("动物研究点", 2);
    private readonly Option popularityGain = Boost("园区人气", 2);
    private readonly Option ticketGain = Boost("门票价格调整", 2, 20);
    private readonly Option animalResearch = Boost("动物研究成长", 2);
    private readonly Option exploreGain = Boost("动物探索发现", 2);
    private readonly Option friendshipGain = Boost("游客亲和点", 2);
    private readonly Option itemGain = Boost("物资获得");
    private readonly Option gear = Boost("游戏速率", 1, 5);

    private readonly Option keepMoney = Toggle("金钱不减", "消费时保留余额，原有购买条件仍有效");
    private readonly Option keepResearch = Toggle("研究点不减", "研究点消费后保留现有数量");
    private readonly Option keepItems = Toggle("物资不减", "使用物资后保留现有库存");
    private readonly Option freeBuild = Toggle("免费建造", "免除设施建造费用");
    private readonly Option freeItems = Toggle("商店免费", "购买商店物品时免除费用");
    private readonly Option setMoney = new("设置金钱", "输入新的金钱余额", Amount);
    private readonly Option setResearch = new("设置动物研究点", "输入新的动物研究点数量", Amount);
    private readonly Option setTicketPrice = new("设置门票价格", "输入新的门票价格", Amount);

    public override Group Normal { get; }
    public override Group[] Groups { get; }

    private static Gameplay? active;
    private static Gameplay? Live => active is { Ready: true } g ? g : null;
    private readonly Harmony hooks;
    private readonly Action<string> warn;
    private bool installed, failed;
    private IntPtr owner, form, save, userData;
    private int slot = -1;
    [ThreadStatic] private static int buildingDepth;

    private const long BalanceLimit = 999_999_999_999L;
    private const int TicketPriceLimit = 999_999;

    public Gameplay(Harmony hooks, Action<string> warn)
    {
        this.hooks = hooks;
        this.warn = warn;
        Normal = new("", moneyGain, researchGain, popularityGain, ticketGain,
            animalResearch, exploreGain, friendshipGain) { ShowZoom = true };
        Groups =
        [
            new("资金与园区", keepMoney, moneyGain, setMoney, popularityGain, ticketGain, setTicketPrice),
            new("动物与研究", keepResearch, researchGain, setResearch, animalResearch, exploreGain, friendshipGain),
            new("设施与物资", freeBuild, freeItems, keepItems, itemGain),
            new("速率与缩放", gear) { ShowZoom = true }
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

    private void Scope(Type type, string method, Option option, Type[]? arguments = null)
    {
        try
        {
            var original = AccessTools.Method(type, method, arguments) ??
                throw new MissingMethodException(type.FullName, method);
            hooks.Patch(original,
                prefix: new HarmonyMethod(typeof(Gameplay), nameof(BeginBuild)),
                finalizer: new HarmonyMethod(typeof(Gameplay), nameof(EndBuild)));
        }
        catch (Exception ex)
        {
            option.Available = false;
            warn($"{type.Name}.{method} 无法启用：{ex}");
        }
    }

    public static void Detach() => active = null;

    private static void Leave()
    {
        if (active is not { } g) return;
        g.Ready = false;
        g.Session++;
        g.Reset();
        g.owner = g.form = g.save = g.userData = IntPtr.Zero;
        g.slot = -1;
    }

    public override void Refresh()
    {
        try
        {
            var app = BaseScreen() == nameof(GameForm) ? AppData.GetInstance() : null;
            var balances = app?.save_?.lngs;
            int moneyIndex = AppData.SAVEL_MONEY;
            if (app?.frmGame_ == null || app.map_ == null || AppData.udat_ == null || app.save_ == null ||
                balances == null || moneyIndex < 0 || moneyIndex >= balances.Length)
            {
                if (Ready) Leave();
                Status = "进入动物园经营画面后可用";
                return;
            }

            if (!installed)
            {
                active = this;
                Install();
                installed = true;
            }
            int currentSlot = AppData.currentSaveSlot_;
            if (owner != app.Pointer || form != app.frmGame_.Pointer || save != app.save_.Pointer ||
                userData != AppData.udat_.Pointer || slot != currentSlot)
            {
                Reset();
                Session++;
                (owner, form, save, userData, slot) =
                    (app.Pointer, app.frmGame_.Pointer, app.save_.Pointer, AppData.udat_.Pointer, currentSlot);
            }

            Balance = balances[moneyIndex];
            Limit = BalanceLimit;
            Status = $"金钱 {Balance:N0}  ·  动物研究 {AppData.udat_.Get_researchPoint(UserData.RESEARCHP_ANIMAL):N0}  ·  人气 {AppData.udat_.Get_townPopularPoint():N0}  ·  门票 {AppData.udat_.Get_ticketPrice():N0}";
            Ready = true;
            failed = false;
        }
        catch (Exception ex)
        {
            if (Ready) Leave();
            Status = "暂时无法读取动物园数据";
            if (!failed) warn(ex.ToString());
            failed = true;
        }
    }

    private bool Owns(AppData? app) => app != null && app.Pointer == owner && app.save_?.Pointer == save &&
        AppData.udat_?.Pointer == userData && AppData.currentSaveSlot_ == slot;

    private bool Owns(UserData? data) => data != null && data.Pointer == userData &&
        AppData.GetInstance() is { } app && Owns(app) && AppData.udat_?.Pointer == data.Pointer;

    private void Install()
    {
        Bind(typeof(AppData), nameof(AppData.LoadGame), nameof(Leave), false, [],
            [typeof(int), typeof(bool)]);
        Bind(typeof(AppData), nameof(AppData.NewGame), nameof(Leave), false, [],
            [typeof(int), typeof(string), typeof(bool), typeof(int)]);
        Bind(typeof(TitleForm), nameof(TitleForm.Init), nameof(Leave), false, []);
        Bind(typeof(kairo.unity.form.FormManagerBase), "GetTargetFps", nameof(FrameRate), true, [gear]);

        Bind(typeof(AppData), nameof(AppData.Add_money), nameof(AddMoney), false, [moneyGain, keepMoney],
            [typeof(long), typeof(int)]);
        Bind(typeof(AppData), nameof(AppData.Sub_money), nameof(SubMoney), false, [keepMoney, freeBuild],
            [typeof(int), typeof(int)]);
        Bind(typeof(AppData), nameof(AppData.ChPayMoney), nameof(BuildCost), false, [freeBuild],
            [typeof(int)]);
        Bind(typeof(UserData), nameof(UserData.Add_researchPoint), nameof(AddResearch), false, [researchGain],
            [typeof(int), typeof(int)]);
        Bind(typeof(UserData), nameof(UserData.Sub_researchPoint), nameof(SubResearch), false, [keepResearch],
            [typeof(int), typeof(int)]);
        Bind(typeof(UserData), nameof(UserData.Add_townPopularPoint), nameof(AddPopularity), false, [popularityGain],
            [typeof(int)]);
        Bind(typeof(UserData), nameof(UserData.Add_ticketPrice), nameof(AddTicketPrice), false, [ticketGain],
            [typeof(int)]);

        Bind(typeof(ItemData), nameof(ItemData.AddItem), nameof(AddItem), false, [itemGain], [typeof(int)]);
        Bind(typeof(ItemData), nameof(ItemData.SubItem), nameof(SubItem), false, [keepItems], [typeof(int)]);
        Bind(typeof(ItemData), nameof(ItemData.Get_price), nameof(ItemPrice), true, [freeItems],
            [typeof(bool), typeof(int)]);
        Bind(typeof(AnimalData), nameof(AnimalData.Add_researchExp), nameof(AddAnimalResearch), false,
            [animalResearch], [typeof(int), typeof(bool)]);
        Bind(typeof(AnimalData), nameof(AnimalData.Add_explreFindValue), nameof(AddExplore), false,
            [exploreGain], [typeof(int)]);
        Bind(typeof(Character2), nameof(Character2.Add_frientPointAndEff), nameof(AddFriendship), false,
            [friendshipGain], [typeof(int), typeof(bool)]);
        Bind(typeof(TenantData), nameof(TenantData.Get_buildCost), nameof(BuildPrice), true, [freeBuild]);

        Scope(typeof(GameForm), nameof(GameForm.Ch_build), freeBuild,
            [typeof(int), typeof(int), typeof(int), typeof(bool)]);
        Scope(typeof(GameForm), nameof(GameForm.Ch_buildAll), freeBuild,
            [typeof(int), typeof(int), typeof(int), typeof(TenantData), typeof(bool)]);
        Scope(typeof(TenantData), nameof(TenantData.Build), freeBuild,
            [typeof(Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<int>), typeof(int), typeof(int), typeof(bool), typeof(bool)]);
    }
}
