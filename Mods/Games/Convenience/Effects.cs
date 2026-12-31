using data;
using form;
using game;
using main;
using map;
using savedata;
using HarmonyLib;

namespace KairoMods;

internal sealed partial class Gameplay
{
    private static long Gain(long delta, long current, Option option)
    {
        if (delta <= 0 || !option.Enabled || current < 0) return delta;
        if (current >= BalanceLimit) return 0;
        long room = BalanceLimit - current;
        return delta > room / option.Value ? room : delta * option.Value;
    }

    private static int Scale(int value, Option option)
    {
        if (value <= 0 || !option.Enabled) return value;
        return (int)Math.Min(int.MaxValue / 2L, (long)value * option.Value);
    }

    private static void AddMoney(AppData __instance, ref long __0)
    {
        if (Live is not { } g || !g.Owns(__instance)) return;
        __0 = __0 < 0 && g.keepMoney.Enabled ? 0 : Gain(__0, Read(__instance, SaveData.SAVEL_MONEY), g.income);
    }

    private static void SubMoney(AppData __instance, ref long __0)
    {
        if (__0 > 0 && Live is { } g && g.Owns(__instance) && g.keepMoney.Enabled) __0 = 0;
    }

    private static void AddKPoints(AppData __instance, ref long __0)
    {
        if (Live is not { } g || !g.Owns(__instance)) return;
        __0 = __0 < 0 && g.keepKPoints.Enabled ? 0 : Gain(__0, Read(__instance, SaveData.SAVEL_KPOINT), g.kPointGain);
    }

    private static void SubKPoints(AppData __instance, ref long __0)
    {
        if (__0 > 0 && Live is { } g && g.Owns(__instance) && g.keepKPoints.Enabled) __0 = 0;
    }

    private static void AddIdeas(AppData __instance, ref long __0)
    {
        if (Live is not { } g || !g.Owns(__instance)) return;
        __0 = __0 < 0 && g.keepIdeas.Enabled ? 0 : Gain(__0, Read(__instance, SaveData.SAVEL_IDEA), g.ideaGain);
    }

    private static void SubIdeas(AppData __instance, ref long __0)
    {
        if (__0 > 0 && Live is { } g && g.Owns(__instance) && g.keepIdeas.Enabled) __0 = 0;
    }

    private static void AddKnowledge(AppData __instance, ref long __0)
    {
        if (Live is not { } g || !g.Owns(__instance)) return;
        __0 = __0 < 0 && g.keepKnowledge.Enabled ? 0 :
            Gain(__0, Read(__instance, SaveData.SAVEL_KNOWLEDGE), g.knowledgeGain);
    }

    private static void SubKnowledge(AppData __instance, ref long __0)
    {
        if (__0 > 0 && Live is { } g && g.Owns(__instance) && g.keepKnowledge.Enabled) __0 = 0;
    }

    private static void BuildPrice(GameForm __instance, ref int __result)
    {
        if (__result > 0 && Live is { } g && g.freeBuild.Enabled && OwnsCurrent(g)) __result = 0;
    }

    private static void AreaPrice(AreaData __instance, bool __0, ref int __result)
    {
        if (__result > 0 && Live is { } g && g.freeArea.Enabled && OwnsCurrent(g)) __result = 0;
    }

    private static void RestockPrice(Building __instance, int __0, ref int __result)
    {
        if (__result > 0 && Live is { } g && g.freeRestock.Enabled && Building.apdat_ != null &&
            g.Owns(Building.apdat_)) __result = 0;
    }

    private static void Upkeep(Building __instance, ref int __result)
    {
        if (__result > 0 && Live is { } g && g.freeUpkeep.Enabled && Building.apdat_ != null &&
            g.Owns(Building.apdat_)) __result = 0;
    }

    private static void ShelfCapacity(PlayerData __instance, int __0, ref int __result)
    {
        if (__result > 0 && Live is { } g && g.shelfCapacity.Enabled && OwnsCurrent(g))
            __result = Scale(__result, g.shelfCapacity);
    }

    private static void StaffExperienceGain(Human __instance, ref int __0)
    {
        if (__0 <= 0 || __instance.type_ != Human.TYPE_CLERK || Live is not { } g ||
            !g.staffExperience.Enabled || Human.apdat_ == null || !g.Owns(Human.apdat_)) return;
        __0 = Scale(__0, g.staffExperience);
    }

    private static void SpendStaffStamina(Human __instance, ref int __0)
    {
        if (__0 > 0 && __instance.type_ == Human.TYPE_CLERK && Live is { } g &&
            g.keepStaffStamina.Enabled && Human.apdat_ != null && g.Owns(Human.apdat_)) __0 = 0;
    }

    private static void StaffSalary(ClerkData __instance, int __0, ref int __result)
    {
        if (__result > 0 && Live is { } g && g.freeSalary.Enabled && OwnsCurrent(g)) __result = 0;
    }
}
