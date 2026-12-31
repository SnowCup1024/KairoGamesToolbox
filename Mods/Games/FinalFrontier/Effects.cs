using data;
using form;
using game;
using HarmonyLib;
using ui;
using savedata;
using BattleCtrl = game.battle.BattleCtrl;
using BattleHuman = game.battle.BattleHuman;

namespace KairoMods;

internal sealed partial class Gameplay
{
    public override string Preview(Option action) => action == fillItems ? "每种已有库存补至上限" : "";

    public override long Current(Option option) => Ready && option == setMoney && AppData.GetInstance() is { } app &&
        Owns(app) ? app.GetMoney() : 0;

    public override long Maximum(Option option) => Ready && option == setMoney && AppData.GetInstance() is { } app &&
        Owns(app) ? Math.Max(0, app.GetMoneyMax()) : 0;

    public override string Execute(Option action, long? amount)
    {
        if (!Cheats || !Ready || !action.Available || BaseScreen() != nameof(GameForm) ||
            AppData.GetInstance() is not { } app || !Owns(app) || slot != AppData.currentSaveSlot_)
            return "当前经营会话不可用";

        if (action == setMoney)
        {
            long max = Math.Max(0, app.GetMoneyMax());
            if (amount is not long value || value < 0 || value > max) return "金额超出当前上限";
            app.save_.lngs[SaveData.SAVEL_MONEY] = value;
            Balance = value;
            return $"当前金钱   {value:N0}";
        }
        if (action != fillItems) return "当前操作不可用";

        int changed = 0;
        var seen = new HashSet<IntPtr>();
        foreach (var list in new[] { ItemData.GetSyouhiItemList(), ItemData.GetSozaiItemList() })
        {
            for (int i = 0; list != null && i < list.Count; i++)
            {
                var item = list[i];
                if (item == null || !seen.Add(item.Pointer)) continue;
                int current = item.GetStockNum(), max = item.haveMax_;
                if (current <= 0 || max <= current) continue;
                item.AddStockNum(max - current);
                changed++;
            }
        }
        return changed > 0 ? $"已补充 {changed} 种已有物资" : "没有需要补充的已有物资";
    }

    private static long Gain(long amount, long current, long max, Option option)
    {
        if (amount <= 0 || !option.Enabled || current < 0 || current >= max) return amount;
        long room = max - current;
        return amount > room / option.Value ? room : amount * option.Value;
    }

    private static int Gain(int amount, int current, int max, Option option)
    {
        if (amount <= 0 || !option.Enabled || current < 0 || current >= max) return amount;
        long room = (long)max - current;
        return amount > room / option.Value ? (int)room : amount * option.Value;
    }

    private static void AddMoney(AppData __instance, ref long __0)
    {
        if (Live is not { } g || !g.Owns(__instance) || __0 <= 0) return;
        __0 = Gain(__0, __instance.GetMoney(), __instance.GetMoneyMax(), g.moneyGain);
    }

    private static void SubMoney(AppData __instance, ref long __0)
    {
        if (__0 <= 0 || Live is not { } g || !g.Owns(__instance)) return;
        if (g.keepMoney.Enabled || (buildingDepth > 0 && g.freeBuild.Enabled)) __0 = 0;
    }

    private static void AddResearch(AppData __instance, int __0, ref int __1)
    {
        if (Live is not { } g || !g.Owns(__instance) || __1 <= 0) return;
        __1 = Gain(__1, __instance.GetResearchPoint(__0), __instance.GetResearchPointMax(), g.researchGain);
    }

    private static void SubResearch(AppData __instance, int __0, ref int __1)
    {
        if (__1 > 0 && Live is { } g && g.Owns(__instance) && g.keepResearch.Enabled) __1 = 0;
    }

    private static void AddMedal(AppData __instance, ref int __0)
    {
        if (Live is not { } g || !g.Owns(__instance) || __0 <= 0) return;
        __0 = Gain(__0, __instance.GetMedal(), __instance.GetMedalMax(), g.medalGain);
    }

    private static void SubMedal(AppData __instance, ref int __0)
    {
        if (__0 > 0 && Live is { } g && g.Owns(__instance) && g.keepMedals.Enabled) __0 = 0;
    }

    private static void BeginBuild(out bool __state)
    {
        __state = Live?.freeBuild.Enabled == true;
        if (__state) buildingDepth++;
    }

    private static void EndBuild(bool __state)
    {
        if (__state && buildingDepth > 0) buildingDepth--;
    }

    private static void RoadPrice(ref int __result)
    {
        if (__result > 0 && Live?.freeBuild.Enabled == true) __result = 0;
    }

    private static void Upkeep(AppData __instance, ref int __result)
    {
        if (__result > 0 && Live is { } g && g.freeUpkeep.Enabled && g.Owns(__instance)) __result = 0;
    }

    private static void Build(Building __instance)
    {
        if (Live is { } g && g.fastBuild.Enabled && g.Owns(Building.apdat_) &&
            __instance.buildWait_ > 1 && __instance.buildMaxWait_ > 0)
            __instance.buildWait_ = 1;
    }

    private static void ResearchCost(KenkyuuData __instance, ref int __result)
    {
        if (__result > 0 && Live is { } g && g.freeResearch.Enabled && g.Owns(KenkyuuData.apdat_))
            __result = 0;
    }

    private static void EquipmentCost(ItemData __instance, ref int __result)
    {
        if (__result > 0 && Live is { } g && g.freeEquipment.Enabled && g.Owns(AppData.GetInstance())) __result = 0;
    }

    private static void AddStock(ItemData __instance, ref int __0)
    {
        if (__0 <= 0 || Live is not { } g || !g.itemGain.Enabled || !g.Owns(AppData.GetInstance())) return;
        int current = __instance.GetStockNum();
        int max = __instance.haveMax_;
        if (max > current) __0 = Gain(__0, current, max, g.itemGain);
    }

    private static void SubStock(ItemData __instance, ref int __0)
    {
        if (__0 > 0 && Live is { } g && g.keepItems.Enabled && g.Owns(AppData.GetInstance())) __0 = 0;
    }

    private static void AddStamina(Human __instance, ref int __0)
    {
        if (__0 <= 0 || Live is not { } g || !g.staminaGain.Enabled || !g.Owns(Human.apdat_)) return;
        __0 = Gain(__0, __instance.GetStamina(), __instance.GetStaminaLimit(), g.staminaGain);
    }

    private static void SubStamina(Human __instance, ref int __0)
    {
        if (__0 > 0 && Live is { } g && g.keepStamina.Enabled && g.Owns(Human.apdat_)) __0 = 0;
    }

    private static void Walk(Human __instance, ref float __result)
    {
        if (__result > 0 && Live is { } g && g.walk.Enabled && g.Owns(Human.apdat_))
            __result *= g.walk.Value;
    }

    private static BattleCtrl? CurrentBattle(Gameplay g)
    {
        var app = AppData.GetInstance();
        return g.Owns(app) ? app?.battleCtrl_ : null;
    }

    private static bool Contains(Il2CppSystem.Collections.Generic.List<BattleHuman>? list, BattleHuman target)
    {
        for (int i = 0; list != null && i < list.Count; i++)
            if (list[i]?.Pointer == target.Pointer) return true;
        return false;
    }

    private static void BattleWalk(BattleHuman __instance, ref float __result)
    {
        if (__result > 0 && Live is { } g && g.battleWalk.Enabled && CurrentBattle(g) is { } battle &&
            Contains(battle.players_, __instance))
            __result *= g.battleWalk.Value;
    }

    private static void BattleHealth(BattleHuman __instance, ref int __0)
    {
        if (__0 > 0 && Live is { } g && g.battleGuard.Enabled && CurrentBattle(g) is { } battle &&
            Contains(battle.players_, __instance))
            __0 = 0;
    }

    private static void BattleHit(BattleCtrl __instance, BattleHuman __0, BattleHuman __1, ref int __result)
    {
        if (__result <= 0 || Live is not { } g || !g.battleDamage.Enabled || CurrentBattle(g) is not { } battle ||
            battle.Pointer != __instance.Pointer || !Contains(battle.players_, __0) || !Contains(battle.enemies_, __1))
            return;
        __result = Gain(__result, 0, int.MaxValue / 2, g.battleDamage);
    }
}



