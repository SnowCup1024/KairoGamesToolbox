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

    private sealed class Wallet(string name, int normal)
    {
        public readonly Option Gain = Boost(name + "获得", normal);
        public readonly Option Keep = Toggle(name + "不减", "保留已有余额，仍需满足原交易条件");
        public readonly Option Set = new("设置" + name, "输入新的余额", Amount);
    }

    private readonly Wallet money = new("金钱", 2);
    private readonly Wallet friends = new("友情点", 1);
    private readonly Wallet research = new("研究点", 2);
    private readonly Option keepStamina = Toggle("体力不减", "保留基地体力和英雄体力");
    private readonly Option stamina = Boost("体力恢复");
    private readonly Option setStamina = new("设置体力", "输入新的基地体力", Amount);
    private readonly Option keepItems = Toggle("普通道具不减", "使用已发现的非一次性道具时保留库存");
    private readonly Option items = Boost("普通道具获得");
    private readonly Option fillItems = new("补满已有道具", "将已发现的普通道具补到游戏库存上限", ControlKind.Action);
    private readonly Option baseExp = Boost("基地经验成长", 2);
    private readonly Option heroLevel = Boost("英雄等级成长", 2);
    private readonly Option kaizou = Boost("英雄改造点成长", 1);
    private readonly Option keepKaizou = Toggle("改造点不减", "改造英雄时保留已有改造点");
    private readonly Option bond = Boost("英雄友情成长", 1);
    private readonly Option keepStars = Toggle("英雄星级不减", "保留英雄已有星级");
    private readonly Option stars = Boost("英雄星级成长", 1);
    private readonly Option heroSpeed = Boost("英雄移速", 2, 5);
    private readonly Option battleSpeed = Boost("战斗移速", 1, 5);
    private readonly Option battleDamage = Boost("我方伤害", 1);
    private readonly Option battleHp = Toggle("我方生命不减", "战斗中保留我方英雄和机器人生命");
    private readonly Option henshin = Boost("变身能量积累", 1);
    private readonly Option gear = Boost("游戏速率", 1, 5);

    private readonly Harmony hooks;
    private readonly Action<string> warn;
    private static Gameplay? active;
    private static Gameplay? Live => active is { Ready: true } gameplay ? gameplay : null;
    private bool installed, failed;
    private IntPtr owner, form, save;
    private int slot = -1;
    private const long MoneyLimit = 999_999_999_999L;
    private const int CounterLimit = 999_999_999;
    private const int ItemFallbackLimit = 99;

    public override Group Normal { get; }
    public override Group[] Groups { get; }

    public Gameplay(Harmony hooks, Action<string> warn)
    {
        this.hooks = hooks;
        this.warn = warn;
        Normal = new("", money.Gain, research.Gain, baseExp, heroLevel, heroSpeed) { ShowZoom = true };
        Groups =
        [
            new("资金与研究", money.Keep, money.Gain, money.Set,
                friends.Keep, friends.Gain, friends.Set,
                research.Keep, research.Gain, research.Set),
            new("体力与道具", keepStamina, stamina, setStamina, keepItems, items, fillItems),
            new("英雄培养", baseExp, heroLevel, kaizou, keepKaizou, bond, stars, keepStars),
            new("战斗与移动", battleHp, battleDamage, henshin, heroSpeed, battleSpeed),
            new("速率与缩放", gear) { ShowZoom = true }
        ];
        SetCheats(false);
    }

    private void Bind(Type type, string method, string patch, bool after,
        Option[] affected, Type[]? arguments = null)
    {
        try
        {
            var target = AccessTools.Method(type, method, arguments) ?? throw new MissingMethodException(type.Name, method);
            var handler = new HarmonyMethod(typeof(Gameplay), patch);
            hooks.Patch(target, prefix: after ? null : handler, postfix: after ? handler : null);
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
            if (app?.frmGame_ == null || app.save_ == null || app.save_.Pointer == IntPtr.Zero)
            {
                if (Ready) Leave();
                Status = "进入基地经营画面后可用";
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

            Balance = app.GetMoney();
            Limit = Math.Max(Balance, Math.Min(MoneyLimit, app.GetMoneyMax()));
            Status = $"金钱   {Balance:N0}   ·   研究 {app.GetResearchPoint():N0}   ·   体力 {app.GetStamina():N0}";
            Ready = true;
            failed = false;
        }
        catch (Exception ex)
        {
            if (Ready) Leave();
            Status = "暂时无法读取基地数据";
            if (!failed) warn(ex.ToString());
            failed = true;
        }
    }

    private void Install()
    {
        Bind(typeof(AppData), nameof(AppData.LoadGame), nameof(Leave), false, Items.ToArray(), [typeof(int)]);
        Bind(typeof(AppData), nameof(AppData.LoadGame), nameof(Leave), false, Items.ToArray(),
            [typeof(int), typeof(bool), typeof(Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<byte>)]);
        Bind(typeof(AppData), nameof(AppData.NewGame), nameof(Leave), false, Items.ToArray(),
            [typeof(int), typeof(string), typeof(bool)]);
        Bind(typeof(TitleForm), nameof(TitleForm.Init), nameof(Leave), false, []);
        Bind(typeof(FormManagerBase), "GetTargetFps", nameof(FrameRate), true, [gear]);

        Bind(typeof(AppData), nameof(AppData.AddMoney), nameof(AddMoney), false, [money.Gain, money.Keep], [typeof(long)]);
        Bind(typeof(AppData), nameof(AppData.SubMoney), nameof(SubMoney), false, [money.Keep], [typeof(long)]);
        Bind(typeof(AppData), nameof(AppData.AddFriendPoint), nameof(AddFriends), false, [friends.Gain, friends.Keep], [typeof(int)]);
        Bind(typeof(AppData), nameof(AppData.SubFriendPoint), nameof(SubFriends), false, [friends.Keep], [typeof(int)]);
        Bind(typeof(AppData), nameof(AppData.SubFriendPoint), nameof(SubFriends), false, [friends.Keep], [typeof(int), typeof(bool)]);
        Bind(typeof(AppData), nameof(AppData.AddResearchPoint), nameof(AddResearch), false, [research.Gain, research.Keep], [typeof(int)]);
        Bind(typeof(AppData), nameof(AppData.SubResearchPoint), nameof(SubResearch), false, [research.Keep], [typeof(int)]);
        Bind(typeof(AppData), nameof(AppData.SubResearchPoint), nameof(SubResearch), false, [research.Keep], [typeof(int), typeof(bool)]);
        Bind(typeof(AppData), nameof(AppData.AddStamina), nameof(AddStamina), false, [stamina]);
        Bind(typeof(AppData), nameof(AppData.SubStamina), nameof(SubStamina), false, [keepStamina]);
        Bind(typeof(AppData), nameof(AppData.AddExpHonbu), nameof(BaseExperience), false, [baseExp]);

        Bind(typeof(Human), nameof(Human.AddStamina), nameof(AddHeroStamina), false, [stamina]);
        Bind(typeof(Human), nameof(Human.SubStamina), nameof(SubHeroStamina), false, [keepStamina]);
        Bind(typeof(Human), nameof(Human.GetMoveSpeed), nameof(HeroWalk), true, [heroSpeed]);
        Bind(typeof(StageHuman), nameof(StageHuman.GetMoveSpeed), nameof(BattleWalk), true, [battleSpeed]);
        BindAll(typeof(ItemData), nameof(ItemData.AddStock), nameof(AddItem), [items]);
        BindAll(typeof(ItemData), nameof(ItemData.SubStock), nameof(SubItem), [keepItems]);
        Bind(typeof(Equip), nameof(Equip.AddLevel), nameof(EquipLevel), false, [heroLevel]);
        Bind(typeof(EquipData), nameof(EquipData.AddKaizouPoint), nameof(AddKaizou), false, [kaizou]);
        Bind(typeof(EquipData), nameof(EquipData.SubKaizouPoint), nameof(SubKaizou), false, [keepKaizou]);
        Bind(typeof(EquipData), nameof(EquipData.AddYuujyouPoint), nameof(AddBond), false, [bond]);
        Bind(typeof(EquipData), nameof(EquipData.SubStar), nameof(SubStars), false, [keepStars]);
        Bind(typeof(EquipData), nameof(EquipData.AddStar), nameof(AddStars), false, [stars]);
        BindAll(typeof(StageHuman), nameof(StageHuman.Damage), nameof(Damage), [battleHp, battleDamage]);
        Bind(typeof(StageHuman), nameof(StageHuman.AddHenshinPoint), nameof(AddHenshin), false, [henshin]);
    }

    private void BindAll(Type type, string name, string patch, Option[] affected)
    {
        try
        {
            var methods = AccessTools.GetDeclaredMethods(type).Where(method => method.Name == name).ToArray();
            if (methods.Length == 0) throw new MissingMethodException(type.Name, name);
            foreach (var method in methods)
                hooks.Patch(method, prefix: new HarmonyMethod(typeof(Gameplay), patch));
        }
        catch (Exception ex)
        {
            foreach (var option in affected) option.Available = false;
            warn($"{type.Name}.{name} 无法启用：{ex}");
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

    private bool Owns(AppData? app) => app != null && app.Pointer == owner &&
        app.save_?.Pointer == save && AppData.currentSaveSlot_ == slot;

    private bool Owns(ItemData? item, AppData app)
    {
        if (!Owns(app) || item == null || app.itemData_ is not { } list) return false;
        for (int i = 0; i < list.Length; i++)
            if (list[i]?.Pointer == item.Pointer) return true;
        return false;
    }

    private bool Owns(EquipData? item, AppData app)
    {
        if (!Owns(app) || item == null || item.state_ != EquipData.STATE_FINDED || item.remove_ ||
            app.equipData_ is not { } list) return false;
        for (int i = 0; i < list.Length; i++)
            if (list[i]?.Pointer == item.Pointer) return true;
        return false;
    }

    private bool Owns(Equip? equip, AppData app)
    {
        if (!Owns(app) || equip == null || app.equips_ is not { } list) return false;
        for (int i = 0; i < list.Size(); i++)
            if (list.Get(i)?.Pointer == equip.Pointer) return true;
        return false;
    }

    private bool Owns(Human? human, AppData app)
    {
        if (!Owns(app) || human == null || app.humans_ is not { } list) return false;
        if (human.type_ != Human.TYPE_RESIDENT && human.type_ != Human.TYPE_ROBOT) return false;
        for (int i = 0; i < list.Size(); i++)
            if (list.Get(i)?.Pointer == human.Pointer) return true;
        return false;
    }

    public override long Current(Option option)
    {
        if (!Ready || AppData.GetInstance() is not { } app || !Owns(app)) return 0;
        return option == money.Set ? app.GetMoney() :
            option == friends.Set ? app.GetFriendPoint() :
            option == research.Set ? app.GetResearchPoint() :
            option == setStamina ? app.GetStamina() : 0;
    }

    public override long Maximum(Option option)
    {
        if (!Ready || AppData.GetInstance() is not { } app || !Owns(app)) return 0;
        return option == money.Set ? Math.Max(app.GetMoney(), Math.Min(MoneyLimit, app.GetMoneyMax())) :
            option == friends.Set ? CounterLimit :
            option == research.Set ? Math.Max(app.GetResearchPoint(), app.GetResearchPointMax()) :
            option == setStamina ? app.GetStaminaMax() : 0;
    }

    public override string Preview(Option action) => action == fillItems ? "按各道具库存上限补充" : "";

    public override string Execute(Option action, long? amount)
    {
        if (!Cheats || !Ready || !action.Available || BaseScreen() != nameof(GameForm) ||
            AppData.GetInstance() is not { } app || !Owns(app)) return "当前基地会话不可用";

        if (action == fillItems)
        {
            if (app.itemData_ is not { } list) return "道具列表不可用";
            int changed = 0;
            for (int i = 0; i < list.Length; i++)
            {
                var item = list[i];
                if (!OrdinaryItem(item) || item.have_ <= 0) continue;
                int max = ItemMaximum(item);
                if (item.have_ >= max) continue;
                item.have_ = max;
                changed++;
            }
            return changed > 0 ? $"已补满 {changed} 种普通道具" : "没有需要补充的普通道具";
        }

        if (amount is not long value || value < 0 || value > Maximum(action)) return "数值超出当前上限";
        if (action == money.Set) app.money_?.Set(value);
        else if (action == friends.Set) app.friendPoint_?.Set((int)value);
        else if (action == research.Set) app.researchPoint_?.Set((int)value);
        else if (action == setStamina) app.SetStamina((int)value);
        else return "当前操作不可用";
        Balance = app.GetMoney();
        return $"当前{action.Label[2..]}   {Current(action):N0}";
    }

    private static int ItemMaximum(ItemData item) => item.haveMax_ > 0 ? item.haveMax_ : ItemFallbackLimit;

    private static bool OrdinaryItem(ItemData? item) => item != null &&
        item.state_ == ItemData.STATE_FINDED && !item.Check(ItemData.FLAG_ONE_TIME) &&
        !item.purchase_ && string.IsNullOrWhiteSpace(item.productId_);
}
