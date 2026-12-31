using data;
using form;
using game;
using HarmonyLib;
using kairo.unity.form;
using main;

using GameForm = form.GameForm;

namespace KairoMods;

internal sealed partial class Gameplay : Controls
{
    private static Option Boost(string name, int normal = 1, int max = 100) =>
        new(name, $"可输入 1 至 {max} 倍", ControlKind.Factor, max) { NormalMax = normal };
    private static Option Toggle(string name, string hint) => new(name, hint, ControlKind.Switch);

    private readonly Option moneyGain = Boost("金钱收入", 2);
    private readonly Option setMoney = new("设置金钱", "输入新的金钱余额", ControlKind.Amount);
    private readonly Option keepMoney = Toggle("金钱不减", "保留已有金钱，原交易条件仍需满足");
    private readonly Option researchGain = Boost("研究点获得", 2);
    private readonly Option keepResearch = Toggle("研究点不减", "研究点消费后保留数量");
    private readonly Option fillResearch = new("补满研究点", "将所有研究类别补至各自上限", ControlKind.Action);
    private readonly Option medalGain = Boost("奖牌获得倍率");
    private readonly Option keepMedals = Toggle("奖牌不减", "奖牌消费后保留数量");
    private readonly Option setMedals = new("设置奖牌", "输入新的奖牌余额", ControlKind.Amount);
    private readonly Option kairoGain = Boost("开罗点获得倍率");
    private readonly Option keepKairo = Toggle("开罗点不减", "开罗点消费后保留数量");
    private readonly Option setKairo = new("设置开罗点", "输入新的开罗点余额", ControlKind.Amount);
    private readonly Option keepStamina = Toggle("体力不减", "航海和探索消耗体力后保留当前数量");
    private readonly Option setStamina = new("设置体力", "输入新的体力余额", ControlKind.Amount);
    private readonly Option staminaExp = Boost("体力升级经验倍率");
    private readonly Option crewExp = Boost("船员经验", 2);
    private readonly Option crewSpeed = Boost("船员移动速度", 1, 5);
    private readonly Option shipSpeed = Boost("我方航行速度", 2, 5);
    private readonly Option roadCost = Toggle("道路免费", "铺设道路时免除道路金钱费用");
    private readonly Option healCrew = new("恢复我方船员", "将我方船员战斗生命恢复至上限", ControlKind.Action);
    private readonly Option battleSpeed = Boost("我方战斗移速", 1, 5);
    private readonly Option battleDamage = Boost("我方战斗伤害");
    private readonly Option battleGuard = Toggle("我方战斗免伤", "仅保留我方船员的战斗生命");
    private readonly Option gear = Boost("游戏速率", 1, 5);

    private static Gameplay? active;
    private static Gameplay? Live => active is { Ready: true } gameplay ? gameplay : null;
    private readonly Harmony hooks;
    private readonly Action<string> warn;
    private bool installed, failed;
    private IntPtr owner, form, save;
    private int slot = -1;
    private const long MoneyLimit = 999_999_999_999L;
    private const int CounterLimit = 999_999_999;

    public override Group Normal { get; }
    public override Group[] Groups { get; }

    public Gameplay(Harmony hooks, Action<string> warn)
    {
        this.hooks = hooks;
        this.warn = warn;
        Normal = new("", moneyGain, researchGain, crewExp, shipSpeed) { ShowZoom = true };
        Groups =
        [
            new("资金与研究", keepMoney, moneyGain, setMoney,
                keepResearch, researchGain, fillResearch),
            new("奖牌与开罗点", medalGain, keepMedals, setMedals, kairoGain, keepKairo, setKairo),
            new("船员与航行", keepStamina, setStamina, staminaExp, crewExp,
                crewSpeed, shipSpeed, roadCost, healCrew),
            new("战斗", battleSpeed, battleDamage, battleGuard),
            new("速率与缩放", gear) { ShowZoom = true }
        ];
        SetCheats(false);
    }

    private void Bind(Type type, string method, string patch, bool after,
        Option[] affected, Type[]? arguments = null)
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

    private void BindAll(Type type, string method, string patch, Option[] affected)
    {
        try
        {
            var methods = AccessTools.GetDeclaredMethods(type).Where(candidate => candidate.Name == method).ToArray();
            if (methods.Length == 0) throw new MissingMethodException(type.FullName, method);
            foreach (var target in methods)
                hooks.Patch(target, prefix: new HarmonyMethod(typeof(Gameplay), patch));
        }
        catch (Exception ex)
        {
            foreach (var option in affected) option.Available = false;
            warn($"{type.Name}.{method} 无法启用：{ex}");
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
            if (app?.frmGame_ == null || app.player_ == null || app.save_ == null || app.save_.Pointer == IntPtr.Zero)
            {
                if (Ready) Leave();
                Status = "进入船只经营画面后可用";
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

            Balance = app.player_.GetMoney();
            Limit = Math.Max(Balance, MoneyLimit);
            Status = $"金钱   {Balance:N0}   ·   奖牌 {app.player_.GetMedalNum():N0}   ·   体力 {app.player_.GetStamina():N0}";
            Ready = true;
            failed = false;
        }
        catch (Exception ex)
        {
            if (Ready) Leave();
            Status = "暂时无法读取船只数据";
            if (!failed) warn(ex.ToString());
            failed = true;
        }
    }

    private bool Owns(AppData? app) => app != null && app.Pointer == owner &&
        app.save_?.Pointer == save && AppData.currentSaveSlot_ == slot && app.player_ != null;

    private bool Owns(Player? player, AppData app) => Owns(app) && player != null &&
        app.player_?.Pointer == player.Pointer;

    private bool Owns(Human? human, AppData app)
    {
        if (!Owns(app) || human == null || app.allHumans_ is not { } people) return false;
        for (int i = 0; i < people.Size(); i++)
            if (people.Get(i)?.Pointer == human.Pointer) return true;
        return false;
    }

    private bool Owns(Crew? crew, AppData app) => crew?.human_ is { } human && Owns(human, app);

    private bool OwnsPlayerGroup(BattleGroup? group, AppData app)
    {
        if (!Owns(app) || group == null || app.allHumans_ is not { } people) return false;
        for (int i = 0; i < people.Size(); i++)
            if (people.Get(i) is Human human && group.IsForce(human)) return true;
        return false;
    }

    private static long GainLong(long amount, long current, long maximum, Option option)
    {
        if (amount <= 0 || !option.Enabled || current < 0 || current >= maximum) return amount;
        long room = maximum - current;
        return amount > room / option.Value ? room : amount * option.Value;
    }

    private static int GainInt(int amount, int current, int maximum, Option option)
    {
        if (amount <= 0 || !option.Enabled || current < 0 || current >= maximum) return amount;
        long room = (long)maximum - current;
        return amount > room / option.Value ? (int)room : (int)((long)amount * option.Value);
    }

    private long MoneyValue(Player player, long value) => GainLong(value, player.GetMoney(), MoneyLimit, moneyGain);

    private static int ResearchValue(Player player, int type, int value, Option option) =>
        GainInt(value, player.GetResearchPoint(type), Math.Max(player.GetResearchPoint(type), player.GetResearchPointMax(type)), option);

    public override long Current(Option option)
    {
        if (!Ready || AppData.GetInstance() is not { } app || !Owns(app) || app.player_ is not { } player) return 0;
        return option == setMoney ? player.GetMoney() :
            option == setMedals ? player.GetMedalNum() :
            option == setKairo ? player.GetKairoPoint() :
            option == setStamina ? player.GetStamina() : 0;
    }

    public override long Maximum(Option option)
    {
        if (!Ready || AppData.GetInstance() is not { } app || !Owns(app) || app.player_ is not { } player) return 0;
        return option == setMoney ? Math.Max(player.GetMoney(), MoneyLimit) :
            option == setMedals ? Math.Max(player.GetMedalNum(), CounterLimit) :
            option == setKairo ? Math.Max(player.GetKairoPoint(), CounterLimit) :
            option == setStamina ? player.GetStaminaMax() : 0;
    }

    public override string Preview(Option action) => action == fillResearch ?
        "各研究类别补至当前等级上限" : action == healCrew ? "恢复我方船员战斗生命" : "";

    public override string Execute(Option action, long? amount)
    {
        if (!Cheats || !Ready || !action.Available || BaseScreen() != nameof(GameForm) ||
            AppData.GetInstance() is not { } app || !Owns(app) || app.player_ is not { } player)
            return "当前船只会话不可用";

        if (action == fillResearch)
        {
            int changed = 0;
            var list = player.researchPoint_;
            for (int i = 0; list != null && i < list.Length; i++)
            {
                var point = list[i];
                if (point == null) continue;
                int max = Math.Max(player.GetResearchPoint(i), player.GetResearchPointMax(i));
                if (player.GetResearchPoint(i) >= max) continue;
                point.Set(max);
                changed++;
            }
            return changed > 0 ? $"已补满 {changed} 类研究点" : "研究点已达到当前上限";
        }

        if (action == healCrew)
        {
            int changed = 0;
            var people = app.allHumans_;
            for (int i = 0; people != null && i < people.Size(); i++)
            {
                if (people.Get(i) is not Human human || human.crew_ is not { } crew) continue;
                int max = crew.GetHPMax();
                if (max <= crew.battleHP_) continue;
                crew.battleHP_ = max;
                changed++;
            }
            return changed > 0 ? $"已恢复 {changed} 名我方船员的战斗生命" : "我方船员战斗生命已满";
        }

        if (amount is not long value || value < 0 || value > Maximum(action)) return "数值超出当前上限";
        if (action == setMoney) player.money_?.Set(value);
        else if (action == setMedals) player.medalBank_?.Set((int)value);
        else if (action == setKairo) player.kairoPoint_?.Set((int)value);
        else if (action == setStamina && player.stamina_ is { } stamina && Player.STAMINA_NOW >= 0 && Player.STAMINA_NOW < stamina.Length)
            stamina[Player.STAMINA_NOW]?.Set(value);
        else return "当前操作不可用";

        Balance = player.GetMoney();
        return $"当前{action.Label[2..]}   {Current(action):N0}";
    }

    private void Install()
    {
        Bind(typeof(AppData), nameof(AppData.LoadGame), nameof(Leave), false, [],
            [typeof(int), typeof(Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<byte>), typeof(bool)]);
        Bind(typeof(AppData), nameof(AppData.NewGame), nameof(Leave), false, [],
            [typeof(int), typeof(string), typeof(string), typeof(bool), typeof(int), typeof(int), typeof(int)]);
        Bind(typeof(TitleForm), nameof(TitleForm.Init), nameof(Leave), false, []);
        Bind(typeof(FormManagerBase), "GetTargetFps", nameof(FrameRate), true, [gear]);

        Bind(typeof(Player), nameof(Player.AddMoney), nameof(AddMoney), false,
            [moneyGain, keepMoney], [typeof(int), typeof(long)]);
        Bind(typeof(Player), nameof(Player.AddResearchPoint), nameof(AddResearchPoint), false,
            [researchGain, keepResearch], [typeof(int), typeof(int), typeof(int)]);
        Bind(typeof(Player), nameof(Player.AddKairoPoint), nameof(AddKairoPoint), false,
            [kairoGain, keepKairo], [typeof(int)]);
        BindAll(typeof(AppData), nameof(AppData.AddMedal), nameof(AddMedal), [medalGain]);
        BindAll(typeof(AppData), nameof(AppData.SubMedal), nameof(SubMedal), [keepMedals]);
        Bind(typeof(Player), nameof(Player.AddStaminaExp), nameof(AddStaminaExp), false,
            [staminaExp], [typeof(int)]);
        Bind(typeof(Player), nameof(Player.UseStamina), nameof(UseStamina), false,
            [keepStamina], [typeof(int)]);
        Bind(typeof(Player), nameof(Player.GetSubQuestStamina), nameof(SubStamina), true,
            [keepStamina], [typeof(int)]);
        Bind(typeof(Player), nameof(Player.GetSubSailingStamina), nameof(SubStamina), true,
            [keepStamina], [typeof(int)]);
        Bind(typeof(Crew), nameof(Crew.AddExp), nameof(CrewExperience), false,
            [crewExp], [typeof(int)]);
        Bind(typeof(Crew), nameof(Crew.AddDamage), nameof(CrewDamage), false,
            [battleGuard], [typeof(int)]);
        Bind(typeof(Human), nameof(Human.GetMoveSpeed), nameof(CrewWalk), true,
            [crewSpeed], []);
        Bind(typeof(WorldVehicle), nameof(WorldVehicle.GetMoveSpeed), nameof(ShipWalk), true,
            [shipSpeed], []);
        Bind(typeof(BattleGroup), nameof(BattleGroup.GetMoveSpeed), nameof(BattleWalk), true,
            [battleSpeed], []);
        Bind(typeof(DeckFighter), nameof(DeckFighter.GetMoveSpeed), nameof(FighterWalk), true,
            [battleSpeed], []);
        Bind(typeof(FighterBase), nameof(FighterBase.ColDamage), nameof(FighterDamage), false, [battleDamage],
            [typeof(FighterBase), typeof(int), typeof(int), typeof(int), typeof(bool),
                typeof(int), typeof(int), typeof(int), typeof(bool)]);
        Bind(typeof(GameForm), nameof(GameForm.GetBuildRoadPrice), nameof(RoadPrice), true, [roadCost],
            []);
    }

    private static void AddMoney(Player __instance, int __0, ref long __1)
    {
        if (Live is not { } g || AppData.GetInstance() is not { } app || !g.Owns(__instance, app)) return;
        if (__1 < 0 && g.keepMoney.Enabled) { __1 = 0; return; }
        if (__1 > 0) __1 = g.MoneyValue(__instance, __1);
    }

    private static void AddResearchPoint(Player __instance, int __0, int __1, ref int __2)
    {
        if (Live is not { } g || AppData.GetInstance() is not { } app || !g.Owns(__instance, app)) return;
        if (__2 < 0 && g.keepResearch.Enabled) { __2 = 0; return; }
        if (__2 > 0)
        {
            __2 = ResearchValue(__instance, __1, __2, g.researchGain);
        }
    }

    private static void AddKairoPoint(Player __instance, ref int __0)
    {
        if (Live is not { } g || AppData.GetInstance() is not { } app || !g.Owns(__instance, app)) return;
        if (__0 < 0 && g.keepKairo.Enabled) { __0 = 0; return; }
        if (__0 > 0)
            __0 = GainInt(__0, __instance.GetKairoPoint(), CounterLimit, g.kairoGain);
    }

    private static void AddMedal(AppData __instance, ref int __0)
    {
        if (__0 <= 0 || Live is not { } g || !g.Owns(__instance) || g.medalGain.Enabled == false) return;
        int current = __instance.GetMedal();
        __0 = GainInt(__0, current, CounterLimit, g.medalGain);
    }

    private static void SubMedal(AppData __instance, ref int __0)
    {
        if (__0 > 0 && Live is { } g && g.Owns(__instance) && g.keepMedals.Enabled) __0 = 0;
    }

    private static void AddStaminaExp(Player __instance, ref int __0)
    {
        if (__0 <= 0 || Live is not { } g || AppData.GetInstance() is not { } app ||
            !g.Owns(__instance, app) || !g.staminaExp.Enabled) return;
        __0 = GainInt(__0, 0, int.MaxValue / 2, g.staminaExp);
    }

    private static void UseStamina(Player __instance, ref int __0)
    {
        if (__0 > 0 && Live is { } g && AppData.GetInstance() is { } app &&
            g.Owns(__instance, app) && g.keepStamina.Enabled) __0 = 0;
    }

    private static void SubStamina(Player __instance, ref int __result)
    {
        if (__result > 0 && Live is { } g && AppData.GetInstance() is { } app &&
            g.Owns(__instance, app) && g.keepStamina.Enabled) __result = 0;
    }

    private static void CrewExperience(Crew __instance, ref int __0)
    {
        if (__0 <= 0 || Live is not { } g || AppData.GetInstance() is not { } app ||
            !g.Owns(__instance, app)) return;
        __0 = GainInt(__0, 0, int.MaxValue / 2, g.crewExp);
    }

    private static void CrewDamage(Crew __instance, ref int __0)
    {
        if (__0 > 0 && Live is { } g && g.battleGuard.Enabled &&
            AppData.GetInstance() is { } app && g.Owns(__instance, app)) __0 = 0;
    }

    private static void CrewWalk(Human __instance, ref float __result)
    {
        if (__result > 0 && Live is { } g && g.crewSpeed.Enabled &&
            AppData.GetInstance() is { } app && g.Owns(__instance, app)) __result *= g.crewSpeed.Value;
    }

    private static void ShipWalk(WorldVehicle __instance, ref float __result)
    {
        if (__result <= 0 || Live is not { } g || AppData.GetInstance() is not { } app ||
            !g.Owns(app) || app.player_?.currentShip_?.Pointer != __instance.Pointer) return;
        if (g.shipSpeed.Enabled) __result *= g.shipSpeed.Value;
    }

    private static void BattleWalk(BattleGroup __instance, ref float __result)
    {
        if (__result > 0 && Live is { } g && g.battleSpeed.Enabled &&
            AppData.GetInstance() is { } app && g.OwnsPlayerGroup(__instance, app)) __result *= g.battleSpeed.Value;
    }

    private static void FighterWalk(DeckFighter __instance, ref float __result)
    {
        if (__result > 0 && Live is { } g && g.battleSpeed.Enabled &&
            __instance.group_ is { } group && AppData.GetInstance() is { } app &&
            g.OwnsPlayerGroup(group, app)) __result *= g.battleSpeed.Value;
    }

    private static void FighterDamage(FighterBase __instance, FighterBase? __0, ref int __1)
    {
        if (__0 == null || __1 <= 0 || Live is not { } g || !g.battleDamage.Enabled ||
            __instance.groupType_ != FighterBase.GROUP_TYPE_PLAYER ||
            __0.groupType_ != FighterBase.GROUP_TYPE_ENEMY) return;
        __1 = GainInt(__1, 0, int.MaxValue / 2, g.battleDamage);
    }

    private static void RoadPrice(ref int __result)
    {
        if (__result > 0 && Live is { } g && g.roadCost.Enabled && g.Ready &&
            AppData.GetInstance() is { } app && g.Owns(app)) __result = 0;
    }
}
