using data;
using ext.util;
using kairo.unity.util;
using main;

namespace KairoMods;

internal sealed partial class Gameplay
{
    private static int ScaleInt(int amount, Option option)
    {
        if (amount <= 0 || !option.Enabled) return amount;
        return (int)Math.Min(int.MaxValue, (long)amount * option.Value);
    }

    private static long ScaleLong(long amount, Option option)
    {
        if (amount <= 0 || !option.Enabled) return amount;
        return amount > long.MaxValue / option.Value ? long.MaxValue : amount * option.Value;
    }

    private static void AddMoney(AppData __instance, ref int __0)
    {
        if (Live is not { } game || !game.Owns(__instance)) return;
        if (__0 < 0 && game.keepMoney.Enabled) __0 = 0;
        else if (__0 > 0) __0 = ScaleInt(__0, game.moneyGain);
    }

    private static void AddResearch(MySecureProperty __instance, AppData.SAVEI __0, ref int __1, bool __2)
    {
        if (__1 <= 0 || __0 != AppData.SAVEI.RESEARCH_POINT || Live is not { } game ||
            !game.OwnsSave(__instance)) return;
        __1 = ScaleInt(__1, game.researchGain);
    }

    private static void AddAudience(MovieDataMine __instance, ref long __0)
    {
        if (__0 <= 0 || Live is not { } game || !game.Owns(AppData.GetInstance())) return;
        __0 = ScaleLong(__0, game.audienceGain);
    }

    private static void AddMovieParameter(MovieDataMine __instance, EnumData.MovieParam __0, ref int __1)
    {
        if (__1 > 0 && Live is { } game && game.Owns(AppData.GetInstance()))
            __1 = ScaleInt(__1, game.movieParam);
    }

    private static void AddExperience(CharaInfo __instance, ref int __0)
    {
        if (__0 > 0 && Live is { } game && game.Owns(AppData.GetInstance()))
            __0 = ScaleInt(__0, game.actorExp);
    }

    private static void WalkSpeed(CharaInfo __instance, ref float __result)
    {
        if (__result > 0 && Live is { } game && game.walk.Enabled && game.Owns(AppData.GetInstance()))
            __result *= game.walk.Value;
    }

    private static void ProductionCost(MovieDataMine __instance, ref int __result)
    {
        if (__result > 0 && Live is { } game && game.freeProduction.Enabled && game.Owns(AppData.GetInstance()))
            __result = 0;
    }

    private static void ShootingWait(MovieDataMine __instance, ref int __result)
    {
        if (__result > 1 && Live is { } game && game.fastProduction.Enabled && game.Owns(AppData.GetInstance()))
            __result = 1;
    }

    private static void MaintenanceCost(BuildingInfo __instance, ref int __result)
    {
        if (__result > 0 && Live is { } game && game.freeUpkeep.Enabled && game.Owns(AppData.GetInstance()))
            __result = 0;
    }

}
