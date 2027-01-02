using data;
using game;
using main;

namespace KairoMods;

internal sealed partial class Gameplay
{
    private static int Scale(int value, Option option) => value > 0 && option.Enabled
        ? (int)Math.Min(int.MaxValue / 2L, (long)value * option.Value) : value;
    private static void AddMoney(AppData __instance, ref int __0)
    {
        if (Live is not { } g || !g.Owns(__instance)) return;
        if (__0 < 0 && g.keepMoney.Enabled) { __0 = 0; return; }
        if (__0 <= 0 || !g.income.Enabled || __instance.save_?.lngs is not { } values) return;
        int index = AppData.SAVEL_MONEY;
        if (index < 0 || index >= values.Length || values[index] < 0 || values[index] >= BalanceLimit) return;
        __0 = (int)Math.Min(Math.Min((long)__0 * g.income.Value, BalanceLimit - values[index]), int.MaxValue / 2L);
    }
    private static void SubMoney(AppData __instance, ref int __0)
    {
        if (__0 > 0 && Live is { } g && g.Owns(__instance) && g.keepMoney.Enabled) __0 = 0;
    }
    private static void Walk(Human __instance, ref float __result)
    {
        if (__result > 0 && Live is { } g && g.walk.Enabled && AppData.GetInstance() is { } app && g.Owns(__instance, app) &&
            (__instance.objType_ == Human.OBJTYPE_CLERK || __instance.objType_ == Human.OBJTYPE_CUSTOMER))
            __result *= g.walk.Value;
    }
    private static void AddHeart(CustomerData __instance, ref int __0)
    {
        if (__0 > 0 && Live is { } g && AppData.GetInstance() is { } app && g.Owns(__instance, app))
            __0 = Scale(__0, g.hearts);
    }
    private static void AddSkill(ClerkData __instance, ref int __1)
    {
        if (__1 > 0 && Live is { } g && AppData.GetInstance() is { } app && g.Owns(__instance, app))
            __1 = Scale(__1, g.skills);
    }
    private static void Salary(ClerkData __instance, ref int __result)
    {
        if (__result > 0 && Live is { } g && g.freeSalary.Enabled && AppData.GetInstance() is { } app && g.Owns(__instance, app))
            __result = 0;
    }
    private static bool IsClerk(Gameplay g, Human h) => h.objType_ == Human.OBJTYPE_CLERK &&
        AppData.GetInstance() is { } app && g.Owns(h, app);
    private static void Dig(Human __instance, ref int __result)
    {
        if (Live is { } g && g.digging.Enabled && IsClerk(g, __instance)) __result = Scale(__result, g.digging);
    }
    private static void Carry(Human __instance, ref int __result)
    {
        if (Live is { } g && g.carrying.Enabled && IsClerk(g, __instance)) __result = Scale(__result, g.carrying);
    }
    private static void Craft(ClerkData __0, ref int __result)
    {
        if (__0 != null && Live is { } g && g.crafting.Enabled && AppData.GetInstance() is { } app && g.Owns(__0, app))
            __result = Scale(__result, g.crafting);
    }
    private static void BuildCost(ref int __result)
    {
        if (__result > 0 && Live is { } g && g.freeBuild.Enabled && AppData.GetInstance() is { } app && g.Owns(app))
            __result = 0;
    }
}
