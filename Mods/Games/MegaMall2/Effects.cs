using data;
using form;
using game;
using main;

namespace KairoMods;

internal sealed partial class Gameplay
{
    private static int Gain(int delta, long current, long limit, Option option)
    {
        if (delta <= 0 || !option.Enabled || current < 0 || current >= limit) return delta;
        return (int)Math.Min(int.MaxValue, Math.Min(limit - current, (long)delta * option.Value));
    }
    private static int Scale(int value, Option option) => value > 0 && option.Enabled
        ? (int)Math.Min(int.MaxValue / 2L, (long)value * option.Value) : value;
    private static void AddMoney(AppData __instance, ref int __0)
    {
        if (Live is not { } g || !g.Owns(__instance)) return;
        __0 = __0 < 0 && g.keepMoney.Enabled ? 0 : Gain(__0, __instance.GetMoney(), MoneyLimit, g.money);
    }
    private static void SubMoney(AppData __instance, ref int __0)
    {
        if (__0 > 0 && Live is { } g && g.keepMoney.Enabled && g.Owns(__instance)) __0 = 0;
    }
    private static void AddHeart(AppData __instance, ref int __0)
    {
        if (Live is not { } g || !g.Owns(__instance)) return;
        __0 = __0 < 0 && g.keepHeart.Enabled ? 0 : Gain(__0, __instance.GetHeart(), PointLimit, g.heart);
    }
    private static void SubHeart(AppData __instance, ref int __0)
    {
        if (__0 > 0 && Live is { } g && g.keepHeart.Enabled && g.Owns(__instance)) __0 = 0;
    }
    private static void AddPoints(AppData __instance, ref int __0)
    {
        if (Live is not { } g || !g.Owns(__instance)) return;
        __0 = __0 < 0 && g.keepPoints.Enabled ? 0 : Gain(__0, __instance.GetDPoint(), PointLimit, g.points);
    }
    private static void SubPoints(AppData __instance, ref int __0)
    {
        if (__0 > 0 && Live is { } g && g.keepPoints.Enabled && g.Owns(__instance)) __0 = 0;
    }
    private static void BuildCost(SelectForm __instance, ref int __result)
    {
        if (__result > 0 && Live is { } g && g.freeBuild.Enabled && __instance.Pointer == g.form &&
            AppData.GetInstance() is { } app && g.Owns(app)) __result = 0;
    }
    private static void RoadCost(SelectForm __instance, ref int __result)
    {
        if (__result > 0 && Live is { } g && g.freeRoad.Enabled && __instance.Pointer == g.form &&
            AppData.GetInstance() is { } app && g.Owns(app)) __result = 0;
    }
    private static void Maintenance(ref int __result)
    {
        if (__result > 0 && Live is { } g && g.freeMaintenance.Enabled &&
            AppData.GetInstance() is { } app && g.Owns(app)) __result = 0;
    }
    private static void Stock(TenantData __instance, ref int __result)
    {
        if (__result > 0 && Live is { } g && g.stock.Enabled && g.Owns(__instance)) __result = Scale(__result, g.stock);
    }
    private static void SlotProgress(TenantData __instance, ref int __0)
    {
        if (__0 > 0 && Live is { } g && g.slot.Enabled && g.Owns(__instance))
            __0 = Gain(__0, __instance.slot_point, int.MaxValue / 2, g.slot);
    }
    private static void Walk(Character __instance, ref float __result)
    {
        if (__result > 0 && Live is { } g && g.walk.Enabled && __instance.flg_exist && __instance.flg_inDepart &&
            g.Owns(__instance.apdat_) && __instance.p_data?.Pointer == PlayerData.GetInstance()?.Pointer)
            __result *= g.walk.Value;
    }
}
