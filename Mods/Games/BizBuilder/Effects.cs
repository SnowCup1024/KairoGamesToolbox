using data;
using game;
using main;

namespace KairoMods;

internal sealed partial class Gameplay
{
    private static int Scale(int value, Option option) => value > 0 && option.Enabled
        ? (int)Math.Min(int.MaxValue / 2L, (long)value * option.Value) : value;

    private static void AddMoney(AppData __instance, ref long __0)
    {
        bool outer = moneyDepth++ == 0;
        if (!outer || Live is not { } g || !g.Owns(__instance)) return;
        if (__0 < 0 && g.keepMoney.Enabled) __0 = 0;
        else if (__0 > 0 && g.income.Enabled)
        {
            long current = Money(__instance);
            if (current >= 0 && current < BalanceLimit)
            {
                long room = BalanceLimit - current;
                __0 = __0 > room / g.income.Value ? room : __0 * g.income.Value;
            }
        }
    }
    private static void SubMoney(AppData __instance, ref long __0)
    {
        bool outer = moneyDepth++ == 0;
        if (outer && __0 > 0 && Live is { } g && g.keepMoney.Enabled && g.Owns(__instance)) __0 = 0;
    }
    private static void MoneyExit() => moneyDepth = Math.Max(0, moneyDepth - 1);

    private static void AddResearch(UserData __instance, int __0, ref int __1)
    {
        bool outer = researchDepth++ == 0;
        if (!outer || Live is not { } g || !g.Owns(__instance)) return;
        if (__1 < 0 && g.keepResearch.Enabled) __1 = 0;
        else if (__1 > 0 && g.research.Enabled && __instance.researchPoint_ is { } points && __0 >= 0 && __0 < points.Length)
        {
            int current = points[__0];
            if (current >= 0 && current < 999_999_999)
            {
                long room = 999_999_999L - current;
                __1 = (int)Math.Min(room, (long)__1 * g.research.Value);
            }
        }
    }
    private static void SubResearch(UserData __instance, int __0, ref int __1)
    {
        bool outer = researchDepth++ == 0;
        if (outer && __1 > 0 && Live is { } g && g.keepResearch.Enabled && g.Owns(__instance)) __1 = 0;
    }
    private static void ResearchExit() => researchDepth = Math.Max(0, researchDepth - 1);

    private static void Walk(Human __instance, ref int __result)
    {
        if (Live is { } g && g.walk.Enabled && g.Owns(__instance)) __result = Scale(__result, g.walk);
    }
    private static void StaffExp(Human __instance, ref int __0)
    {
        if (Live is { } g && g.staffExp.Enabled && g.Owns(__instance)) __0 = Scale(__0, g.staffExp);
    }
    private static bool Physical(GuestData __instance) =>
        Live is not { } g || !g.staffStamina.Enabled || !g.Owns(__instance);
    private static void Salary(GuestData __instance, ref int __result)
    {
        if (__result > 0 && Live is { } g && g.salary.Enabled && g.Owns(__instance)) __result = 0;
    }
    private static void Satisfaction(GuestData __instance, int __0, ref int __1)
    {
        if (Live is { } g && g.satisfaction.Enabled && g.Owns(__instance)) __1 = Scale(__1, g.satisfaction);
    }
    private static void ResearchExp(UserData __instance, GuestData __0, ref int __result)
    {
        if (Live is { } g && g.researchExp.Enabled && g.Owns(__instance) && g.Owns(__0))
            __result = Scale(__result, g.researchExp);
    }
}
