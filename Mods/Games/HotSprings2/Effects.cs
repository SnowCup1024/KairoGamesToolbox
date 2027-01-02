using data;
using game;
using ui;
using savedata;
namespace KairoMods;
internal sealed partial class Gameplay
{
    private static long Scale(long value, long current, Option option)
    {
        if (value <= 0 || !option.Enabled || current < 0 || current >= LimitValue) return value;
        long room = LimitValue - current;
        return value > room / option.Value ? Math.Max(value, room) : value * option.Value;
    }
    private static void AddMoney(AppData __instance, ref long __0)
    {
        bool outer = moneyDepth++ == 0;
        if (!outer || Live is not { } g || !g.Owns(__instance)) return;
        if (__0 < 0 && g.keepMoney.Enabled) __0 = 0;
        else __0 = Scale(__0, __instance.save_.lngs[SaveData.SAVEL_MONEY], g.income);
    }
    private static void SubMoney(AppData __instance, ref long __0)
    {
        bool outer = moneyDepth++ == 0;
        if (outer && __0 > 0 && Live is { } g && g.keepMoney.Enabled && g.Owns(__instance)) __0 = 0;
    }
    private static void MoneyExit() => moneyDepth = Math.Max(0, moneyDepth - 1);
    private static void AddPoint(AppData __instance, ref long __0)
    {
        bool outer = pointDepth++ == 0;
        if (!outer || Live is not { } g || !g.Owns(__instance)) return;
        if (__0 < 0 && g.keepPoints.Enabled) __0 = 0;
        else __0 = Scale(__0, __instance.save_.lngs[SaveData.SAVEL_POINT], g.points);
    }
    private static void SubPoint(AppData __instance, ref long __0)
    {
        bool outer = pointDepth++ == 0;
        if (outer && __0 > 0 && Live is { } g && g.keepPoints.Enabled && g.Owns(__instance)) __0 = 0;
    }
    private static void PointExit() => pointDepth = Math.Max(0, pointDepth - 1);
    private static void Upkeep(AppData __instance, ref int __result)
    {
        if (__result > 0 && Live is { } g && g.upkeep.Enabled && g.Owns(__instance)) __result = 0;
    }
    private static void ItemCost(ref int __result)
    {
        if (__result > 0 && Live is { } g && g.itemCost.Enabled && g.Owns(AppData.GetInstance())) __result = 0;
    }
    private static void ResearchCost(ref int __result)
    {
        if (__result > 0 && Live is { } g && g.researchCost.Enabled && g.Owns(AppData.GetInstance())) __result = 0;
    }
    private static void Walk(Human __instance, ref float __result)
    {
        if (__result <= 0 || Live is not { } g || !(g.worker.Enabled || g.customer.Enabled) || !g.Owns(Human.apdat_)) return;
        var option = __instance.type_ == Human.TYPE_WORKER ? g.worker : __instance.type_ == Human.TYPE_CUSTOMER ? g.customer : null;
        if (option?.Enabled == true) __result *= option.Value;
    }
    private static void Satisfaction(Human __instance, ref int __1)
    {
        if (__1 > 0 && Live is { } g && g.satisfaction.Enabled && __instance.type_ == Human.TYPE_CUSTOMER && g.Owns(Human.apdat_))
            __1 = (int)Math.Max(__1, Math.Min(1000000L, (long)__1 * g.satisfaction.Value));
    }
}


