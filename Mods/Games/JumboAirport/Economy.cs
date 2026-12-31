using data;
using form;
using game;
using HarmonyLib;
using savedata;
using ui;

namespace KairoMods;

internal sealed partial class Gameplay
{
    public override long Current(Option option)
    {
        if (!Ready || AppData.GetInstance() is not { } app || !Owns(app) || app.save_?.lngs is not { } values)
            return 0;
        if (option == setMoney && SaveData.SAVEL_MONEY >= 0 && SaveData.SAVEL_MONEY < values.Length)
            return values[SaveData.SAVEL_MONEY];
        if (option == setPoints && SaveData.SAVEL_POINT >= 0 && SaveData.SAVEL_POINT < values.Length)
            return values[SaveData.SAVEL_POINT];
        return 0;
    }

    public override long Maximum(Option option) => BalanceLimit;
    public override string Preview(Option action) => "";

    public override string Execute(Option action, long? amount)
    {
        if (!Cheats || !Ready || !action.Available || BaseScreen() != nameof(GameForm) ||
            AppData.GetInstance() is not { } app || !Owns(app) || app.save_?.lngs is not { } values)
            return "当前机场会话不可用";
        if (amount is not long value || value < 0 || value > BalanceLimit)
            return "数值超出可输入范围";

        if (action == setMoney && SaveData.SAVEL_MONEY >= 0 && SaveData.SAVEL_MONEY < values.Length)
        {
            values[SaveData.SAVEL_MONEY] = value;
            Balance = value;
            return $"当前金钱   {value:N0}";
        }
        if (action == setPoints && SaveData.SAVEL_POINT >= 0 && SaveData.SAVEL_POINT < values.Length)
        {
            values[SaveData.SAVEL_POINT] = value;
            return $"当前机场点数   {value:N0}";
        }
        return "当前操作不可用";
    }

    private static long GainLong(long delta, long current, Option option)
    {
        if (delta <= 0 || !option.Enabled || current < 0 || current >= BalanceLimit) return delta;
        long room = BalanceLimit - current;
        return delta > room / option.Value ? room : delta * option.Value;
    }

    private static int ScaleStock(int delta, int current, Option option)
    {
        if (delta <= 0 || !option.Enabled || current < 0) return delta;
        long room = int.MaxValue / 2L - current;
        if (room <= 0) return 0;
        return (int)Math.Min(room, (long)delta * option.Value);
    }

    private static void AddWallet(ref long delta, long current, Option gain, Option keep)
    {
        if (delta < 0 && keep.Enabled) delta = 0;
        else if (delta > 0) delta = GainLong(delta, current, gain);
    }

    private static void AddMoney(AppData __instance, ref long __0)
    {
        if (Live is { } g && g.Owns(__instance) && __instance.save_?.lngs is { } values &&
            SaveData.SAVEL_MONEY >= 0 && SaveData.SAVEL_MONEY < values.Length)
            AddWallet(ref __0, values[SaveData.SAVEL_MONEY], g.moneyGain, g.keepMoney);
    }

    private static void SubMoney(AppData __instance, ref long __0)
    {
        if (__0 > 0 && Live is { } g && g.Owns(__instance) && g.keepMoney.Enabled) __0 = 0;
    }

    private static void AddPoints(AppData __instance, ref long __0)
    {
        if (Live is { } g && g.Owns(__instance) && __instance.save_?.lngs is { } values &&
            SaveData.SAVEL_POINT >= 0 && SaveData.SAVEL_POINT < values.Length)
            AddWallet(ref __0, values[SaveData.SAVEL_POINT], g.pointGain, g.keepPoints);
    }

    private static void SubPoints(AppData __instance, ref long __0)
    {
        if (__0 > 0 && Live is { } g && g.Owns(__instance) && g.keepPoints.Enabled) __0 = 0;
    }

    private static void BuildPrice(GameForm __instance, ref int __result)
    {
        if (__result > 0 && Live is { } g && g.freeBuild.Enabled &&
            __instance.Pointer == g.form && g.Owns(AppData.GetInstance()))
            __result = 0;
    }

    private static void Upkeep(AppData __instance, ref int __result)
    {
        if (__result > 0 && Live is { } g && g.freeUpkeep.Enabled && g.Owns(__instance))
            __result = 0;
    }

    private static void ItemCost(ItemData __instance, ref int __result)
    {
        if (__result > 0 && Live is { } g && g.freeItems.Enabled && g.Owns(ItemData.apdat_))
            __result = 0;
    }

    private static void ResearchCost(ItemData __instance, ref int __result)
    {
        if (__result > 0 && Live is { } g && g.freeResearch.Enabled && g.Owns(ItemData.apdat_))
            __result = 0;
    }

    private static void ResearchTime(ItemData __instance, ref long __result)
    {
        if (__result <= 1 || Live is not { } g || !g.Owns(ItemData.apdat_)) return;
        if (g.fastResearch.Enabled) __result = 1;
        else if (g.researchSpeed.Enabled) __result = Math.Max(1, __result / g.researchSpeed.Value);
    }

    private static void AddStock(ItemData __instance, ref int __0)
    {
        if (__0 <= 0 || Live is not { } g || !g.itemGain.Enabled || !g.Owns(ItemData.apdat_)) return;
        __0 = ScaleStock(__0, __instance.GetStock(), g.itemGain);
    }

    private static void SubStock(ItemData __instance, ref int __0)
    {
        if (__0 > 0 && Live is { } g && g.keepItems.Enabled && g.Owns(ItemData.apdat_)) __0 = 0;
    }

    private static void PlanePurchaseCost(Airplane __instance, ref int __result)
    {
        if (__result > 0 && Live is { } g && g.freePlane.Enabled && g.Owns(AppData.GetInstance()))
            __result = 0;
    }

    private static void PlaneUpgradeCost(AirplaneData __instance, ref int __result)
    {
        if (__result > 0 && Live is { } g && g.freePlaneUpgrade.Enabled && g.Owns(AppData.GetInstance()))
            __result = 0;
    }

    private static void PlaneImproveTime(ref int __result)
    {
        if (__result > 1 && Live is { } g && g.planeService.Enabled && g.Owns(AppData.GetInstance()))
            __result = Math.Max(1, __result / g.planeService.Value);
    }

    private static void StaffWalk(Human __instance, ref float __result)
    {
        if (__result > 0 && Live is { } g && g.staffSpeed.Enabled &&
            g.Owns(Human.apdat_) && __instance.type_ == Human.TYPE_WORKER)
            __result *= g.staffSpeed.Value;
    }
}
