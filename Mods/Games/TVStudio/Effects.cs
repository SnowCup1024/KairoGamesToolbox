using data;
using game;
using main;

namespace KairoMods;

internal sealed partial class Gameplay
{
    private static long ScaleMoney(long delta, long current, Option option)
    {
        if (delta <= 0 || !option.Enabled || current < 0 || current >= BalanceLimit) return delta;
        long room = BalanceLimit - current;
        return delta > room / option.Value ? room : delta * option.Value;
    }

    private static int ScaleInt(int delta, Option option)
    {
        if (delta <= 0 || !option.Enabled) return delta;
        return (int)Math.Min(int.MaxValue / 2L, (long)delta * option.Value);
    }

    private static void AddMoney(AppData __instance, ref long __0)
    {
        if (Live is { } g && g.Owns(__instance)) __0 = ScaleMoney(__0, __instance.GetMoney(), g.moneyGain);
    }

    private static void SubMoney(AppData __instance, ref long __0)
    {
        if (__0 > 0 && Live is { } g && g.Owns(__instance) && g.keepMoney.Enabled) __0 = 0;
    }

    private static void AddPoints(AppData __instance, ref int __0)
    {
        if (Live is { } g && g.Owns(__instance)) __0 = ScaleInt(__0, g.pointGain);
    }

    private static void SubPoints(AppData __instance, ref int __0)
    {
        if (__0 > 0 && Live is { } g && g.Owns(__instance) && g.keepPoints.Enabled) __0 = 0;
    }

    private static void AddEnergy(Character __instance, ref int __0)
    {
        if (Live is not { } g || !g.Owns(Character.apdat_)) return;
        if (__0 < 0 && g.keepEnergy.Enabled) __0 = 0;
        else if (__0 > 0) __0 = ScaleInt(__0, g.energyGain);
    }

    private static void StaffPower(Character __instance, ref int __result)
    {
        if (__result > 0 && Live is { } g && g.Owns(Character.apdat_))
            __result = ScaleInt(__result, g.staffPower);
    }

    private static void AddItem(ItemData __instance, ref int __0)
    {
        if (__0 > 0 && Live is { } g && g.Owns(ItemData.apdat_)) __0 = ScaleInt(__0, g.itemGain);
    }

    private static void ItemCost(ItemData __instance, ref int __result)
    {
        if (__result > 0 && Live is { } g && g.freeItems.Enabled && g.Owns(ItemData.apdat_)) __result = 0;
    }

    private static void CharacterCost(Character __instance, ref int __result)
    {
        if (__result > 0 && Live is { } g && g.freeContracts.Enabled && g.Owns(Character.apdat_)) __result = 0;
    }

    private static void ProgramCost(Bangumi __instance, ref int __result)
    {
        if (__result > 0 && Live is { } g && g.freePrograms.Enabled && g.Owns(Bangumi.apdat_)) __result = 0;
    }

    private static void FacilityUpkeep(AppData __instance, ref int __result)
    {
        if (__result > 0 && Live is { } g && g.freeFacility.Enabled && g.Owns(__instance)) __result = 0;
    }

    private static void ProgramTime(Human __instance, ref int __result)
    {
        if (__result > 1 && Live is { } g && g.productionSpeed.Enabled && g.Owns(Human.apdat_))
            __result = Math.Max(1, __result / g.productionSpeed.Value);
    }

    private static void StaffMove(Human __instance, ref float __result)
    {
        if (__result <= 0 || Live is not { } g || !g.staffMove.Enabled || !g.Owns(Human.apdat_)) return;
        if (__instance.type_ == Human.TYPE_STAFF || __instance.type_ == Human.TYPE_S_STAFF ||
            __instance.type_ == Human.TYPE_S_TALENT || __instance.type_ == Human.TYPE_S_NARRATION)
            __result *= g.staffMove.Value;
    }
}
