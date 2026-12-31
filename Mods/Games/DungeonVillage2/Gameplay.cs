using data;
using form;
using game;
using HarmonyLib;
using kairo.unity.form;
using main;
using static KairoMods.ControlKind;
using GameForm = form.GameForm;

namespace KairoMods;

internal sealed partial class Gameplay : Controls
{
    private static Option Boost(string name, int normal = 1, int max = 100) =>
        new(name, $"仅放大正向成长，可输入 1 至 {max} 倍", Factor, max) { NormalMax = normal };
    private static Option Toggle(string name, string hint) => new(name, hint, Switch);

    private readonly Option keepMoney = Toggle("金钱不减", "保留现有余额，仍需满足原购买条件");
    private readonly Option moneyGain = Boost("金钱收入", 2);
    private readonly Option setMoney = new("设置金钱", "输入新的金钱余额", Amount);
    private readonly Option popularGain = Boost("城镇人气成长", 2);
    private readonly Option setPopular = new("设置城镇人气", "输入新的城镇人气值", Amount);
    private readonly Option researchGain = Boost("研究点获得", 2);
    private readonly Option keepResearch = Toggle("研究点不减", "研究消费后保留当前点数");
    private readonly Option keepMagicPot = Toggle("魔法壶点数不减", "炼制魔法壶物品时保留现有点数");
    private readonly Option keepItems = Toggle("已有物资不减", "使用已有物资时保留库存");
    private readonly Option itemGain = Boost("物资获得");
    private readonly Option fillItems = new("补满已有物资", "将已有库存补至游戏设定上限", ControlKind.Action);
    private readonly Option heroExp = Boost("我方角色经验", 2);
    private readonly Option battleDamage = Boost("我方战斗伤害");
    private readonly Option battleGuard = Toggle("我方战斗免伤", "只将我方角色受到的战斗伤害归零");
    private readonly Option battleRecovery = Boost("我方战斗恢复");
    private readonly Option gear = Boost("游戏速率", 1, 5);

    public override Group Normal { get; }
    public override Group[] Groups { get; }

    private static Gameplay? active;
    private static Gameplay? Live => active is { Ready: true } gameplay ? gameplay : null;
    [ThreadStatic] private static int popularGainDepth;
    private readonly Harmony hooks;
    private readonly Action<string> warn;
    private bool installed, failed;
    private IntPtr owner, form, save;
    private int slot = -1;
    private const long MoneyLimit = 999_999_999_999L;
    private const int PointLimit = 999_999_999;

    public Gameplay(Harmony hooks, Action<string> warn)
    {
        this.hooks = hooks;
        this.warn = warn;
        Normal = new("", moneyGain, popularGain, researchGain, heroExp) { ShowZoom = true };
        Groups =
        [
            new("资金与城镇", keepMoney, moneyGain, setMoney, popularGain, setPopular,
                keepResearch, researchGain, keepMagicPot),
            new("物资与培养", keepItems, itemGain, fillItems, heroExp),
            new("战斗与速率", battleGuard, battleDamage, battleRecovery, gear) { ShowZoom = true }
        ];
        SetCheats(false);
    }

    private void Bind(Type type, string method, string patch, bool after, Option[] affected, Type[]? arguments = null)
    {
        try
        {
            var target = AccessTools.Method(type, method, arguments) ?? throw new MissingMethodException(type.FullName, method);
            var handler = new HarmonyMethod(typeof(Gameplay), patch);
            hooks.Patch(target, prefix: after ? null : handler, postfix: after ? handler : null);
        }
        catch (Exception ex)
        {
            foreach (var option in affected) option.Available = false;
            warn($"{type.Name}.{method} 无法启用：{ex}");
        }
    }

    private void BindPopular(string method, Type[] arguments)
    {
        try
        {
            var target = AccessTools.Method(typeof(UserData), method, arguments) ??
                throw new MissingMethodException(typeof(UserData).FullName, method);
            hooks.Patch(target,
                prefix: new HarmonyMethod(typeof(Gameplay), nameof(PopularGain)),
                finalizer: new HarmonyMethod(typeof(Gameplay), nameof(EndPopularGain)));
        }
        catch (Exception ex)
        {
            popularGain.Available = false;
            warn($"UserData.{method} 无法启用：{ex}");
        }
    }

    private void BindDefaultItem()
    {
        try
        {
            var target = AccessTools.Method(typeof(ItemData), nameof(ItemData.AddItem), Type.EmptyTypes) ??
                throw new MissingMethodException(typeof(ItemData).FullName, nameof(ItemData.AddItem));
            hooks.Patch(target,
                prefix: new HarmonyMethod(typeof(Gameplay), nameof(BeginDefaultItemGain)),
                postfix: new HarmonyMethod(typeof(Gameplay), nameof(FinishDefaultItemGain)));
        }
        catch (Exception ex)
        {
            itemGain.Available = false;
            warn($"ItemData.AddItem() 无法启用：{ex}");
        }
    }

    public static void Detach() => active = null;

    private static void Leave()
    {
        if (active is not { } gameplay) return;
        gameplay.Ready = false;
        gameplay.Session++;
        gameplay.Reset();
        gameplay.owner = IntPtr.Zero;
        gameplay.form = IntPtr.Zero;
        gameplay.save = IntPtr.Zero;
        gameplay.slot = -1;
    }

    public override void Refresh()
    {
        try
        {
            var app = BaseScreen() == nameof(GameForm) ? AppData.GetInstance() : null;
            if (app?.frmGame_ == null || app.save_ == null || app.save_.Pointer == IntPtr.Zero || AppData.udat_ == null)
            {
                if (Ready) Leave();
                Status = "进入冒险村经营画面后可用";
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

            Balance = Money(app);
            Limit = Math.Max(Balance, MoneyLimit);
            Status = $"金钱   {Balance:N0}   ·   人气 {AppData.udat_.Get_townPopularPoint():N0}   ·   城镇等级 {AppData.udat_.Get_townRank()}";
            Ready = true;
            failed = false;
        }
        catch (Exception ex)
        {
            if (Ready) Leave();
            Status = "暂时无法读取冒险村数据";
            if (!failed) warn(ex.ToString());
            failed = true;
        }
    }

    private void Install()
    {
        Bind(typeof(AppData), nameof(AppData.LoadGame), nameof(Leave), false, Items.ToArray(),
            [typeof(int), typeof(bool)]);
        Bind(typeof(AppData), nameof(AppData.NewGame), nameof(Leave), false, Items.ToArray(),
            [typeof(int), typeof(string), typeof(bool), typeof(int)]);
        Bind(typeof(TitleForm), nameof(TitleForm.Init), nameof(Leave), false, []);
        Bind(typeof(FormManagerBase), "GetTargetFps", nameof(FrameRate), true, [gear]);

        Bind(typeof(AppData), nameof(AppData.Add_money), nameof(AddMoney), false,
            [moneyGain, keepMoney], [typeof(long), typeof(int)]);
        Bind(typeof(AppData), nameof(AppData.Sub_money), nameof(SubMoney), false,
            [keepMoney], [typeof(int), typeof(int)]);
        BindPopular(nameof(UserData.Add_townPopularPoint), [typeof(int)]);
        BindPopular(nameof(UserData.Add_townPopularPoint_regist), [typeof(int), typeof(bool), typeof(int)]);
        BindPopular(nameof(UserData.Add_townPopularPointNow), [typeof(int), typeof(bool)]);
        Bind(typeof(UserData), nameof(UserData.Add_researchPoint), nameof(AddResearch), false,
            [researchGain], [typeof(int), typeof(int)]);
        Bind(typeof(UserData), nameof(UserData.Sub_researchPoint), nameof(SubResearch), false,
            [keepResearch], [typeof(int), typeof(int)]);
        Bind(typeof(UserData), nameof(UserData.SubMagicPotPoint), nameof(FreeMagicPot), false,
            [keepMagicPot], [typeof(MagicPotRecipeData)]);
        Bind(typeof(ItemData), nameof(ItemData.AddItem), nameof(AddItem), false,
            [itemGain], [typeof(int)]);
        BindDefaultItem();
        Bind(typeof(ItemData), nameof(ItemData.SubItem), nameof(SubItem), false,
            [keepItems], Type.EmptyTypes);
        Bind(typeof(CharacterData), nameof(CharacterData.AddExp), nameof(AddExperience), false,
            [heroExp], [typeof(int), typeof(bool)]);
        Bind(typeof(Character2), nameof(Character2.Add_damage), nameof(Damage), false,
            [battleDamage, battleGuard], [typeof(Character2), typeof(Character2), typeof(int)]);
        Bind(typeof(Character2), nameof(Character2.Add_Recover), nameof(Recover), false,
            [battleRecovery], [typeof(int), typeof(Character2)]);
    }

    private bool Owns(AppData? app) => app != null && app.Pointer == owner &&
        app.save_?.Pointer == save && AppData.currentSaveSlot_ == slot;

    private bool Owns(UserData? data, AppData app) => Owns(app) && data != null &&
        AppData.udat_?.Pointer == data.Pointer;

    private bool Owns(ItemData? item, AppData app)
    {
        if (!Owns(app) || item == null || app.itemData_ is not { } list) return false;
        for (int i = 0; i < list.Length; i++)
            if (list[i]?.Pointer == item.Pointer) return true;
        return false;
    }

    private bool Owns(CharacterData? character, AppData app)
    {
        if (!Owns(app) || character == null || app.characterData_ is not { } list) return false;
        for (int i = 0; i < list.Length; i++)
            if (list[i]?.Pointer == character.Pointer) return true;
        var actor = character.Get_charaObj();
        return actor != null && actor.Is_userTeam();
    }

    private bool OwnsBattleMember(Character2? character, AppData app) => Owns(app) &&
        character != null && character.Is_userTeam() && Character2.Is_battleChara(character);

    private static long Money(AppData app) => app.save_?.lngs is { } values &&
        AppData.SAVEL_MONEY >= 0 && AppData.SAVEL_MONEY < values.Length ? values[AppData.SAVEL_MONEY] : 0;

    public override long Current(Option option)
    {
        if (!Ready || AppData.GetInstance() is not { } app || !Owns(app)) return 0;
        if (option == setMoney) return Money(app);
        if (option == setPopular) return AppData.udat_.Get_townPopularPoint();
        return 0;
    }

    public override long Maximum(Option option)
    {
        if (!Ready || AppData.GetInstance() is not { } app || !Owns(app)) return 0;
        if (option == setMoney) return Math.Max(Money(app), MoneyLimit);
        if (option == setPopular) return Math.Max(AppData.udat_.Get_townPopularPoint(), PointLimit);
        return 0;
    }

    public override string Preview(Option action) => action == fillItems ? "补至各物资当前库存上限" : "";

    public override string Execute(Option action, long? amount)
    {
        if (!Cheats || !Ready || !action.Available || BaseScreen() != nameof(GameForm) ||
            AppData.GetInstance() is not { } app || !Owns(app)) return "当前冒险村会话不可用";

        if (action == fillItems)
        {
            if (app.itemData_ is not { } list) return "物资列表不可用";
            int changed = 0;
            for (int i = 0; i < list.Length; i++)
            {
                var item = list[i];
                if (!Owns(item, app)) continue;
                int current = item.Get_haveNum();
                int maximum = item.stockMax_;
                if (current <= 0 || maximum <= current) continue;
                item.Set_haveNum(maximum);
                changed++;
            }
            return changed > 0 ? $"已补满 {changed} 种已有物资" : "没有需要补充的已有物资";
        }

        if (amount is not long value || value < 0 || value > Maximum(action)) return "数值超出当前上限";
        if (action == setMoney)
        {
            if (app.save_?.lngs is not { } values || AppData.SAVEL_MONEY < 0 || AppData.SAVEL_MONEY >= values.Length)
                return "金钱数据不可用";
            values[AppData.SAVEL_MONEY] = value;
            Balance = value;
            return $"当前金钱   {value:N0}";
        }
        if (action == setPopular)
        {
            if (AppData.udat_ == null) return "城镇数据不可用";
            AppData.udat_.Set_townPopularPoint((int)value);
            return $"当前城镇人气   {AppData.udat_.Get_townPopularPoint():N0}";
        }
        return "当前操作不可用";
    }
}
