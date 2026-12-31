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
            return "当前城镇会话不可用";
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
            return $"当前町点   {value:N0}";
        }
        return "当前操作不可用";
    }

    private static long GainLong(long delta, long current, Option option)
    {
        if (delta <= 0 || !option.Enabled || current < 0 || current >= BalanceLimit) return delta;
        long room = BalanceLimit - current;
        return delta > room / option.Value ? room : delta * option.Value;
    }

    private static int ScaleInt(int delta, Option option)
    {
        if (delta <= 0 || !option.Enabled || delta >= int.MaxValue / 2) return delta;
        return (int)Math.Min(int.MaxValue / 2L, (long)delta * option.Value);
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

    private static void BuildPrice(ref int __result)
    {
        if (__result > 0 && Live?.freeBuild.Enabled == true) __result = 0;
    }

    private static void DevelopCost(AppData __instance, ref int __result)
    {
        if (__result > 0 && Live is { } g && g.freeDevelop.Enabled && g.Owns(__instance)) __result = 0;
    }

    private static void UpgradeCost(ref int __result)
    {
        if (__result > 0 && Live?.freeUpgrade.Enabled == true) __result = 0;
    }

    private static void InvestCost(QuestData __instance, ref int __result)
    {
        if (__result > 0 && Live?.freeInvest.Enabled == true) __result = 0;
    }

    private static void ItemCost(ItemData __instance, ref int __result)
    {
        if (__result > 0 && Live is { } g && g.freeItems.Enabled && g.Owns(ItemData.apdat_)) __result = 0;
    }

    private static void Upkeep(AppData __instance, ref int __result)
    {
        if (__result > 0 && Live is { } g && g.freeUpkeep.Enabled && g.Owns(__instance)) __result = 0;
    }

    private static void AddItem(ItemData __instance, ref int __0)
    {
        if (__0 <= 0 || Live is not { } g || !g.itemGain.Enabled || !g.Owns(ItemData.apdat_)) return;
        __0 = ScaleInt(__0, g.itemGain);
    }

    private static void SubItem(ItemData __instance, ref int __0)
    {
        if (__0 > 0 && Live is { } g && g.keepItems.Enabled && g.Owns(ItemData.apdat_)) __0 = 0;
    }

    private static void Satisfaction(Character __instance, ref int __0)
    {
        if (__0 <= 0 || Live is not { } g || !g.satisfaction.Enabled) return;
        int current = __instance.satisfaction_;
        int maximum = __instance.GetSatisfactionMax();
        if (maximum > 0 && current >= 0 && current < maximum)
            __0 = Math.Min(maximum - current, ScaleInt(__0, g.satisfaction));
    }

    private static void Walk(Human __instance, ref float __result)
    {
        if (__result <= 0 || Live is not { } g || !g.move.Enabled || !g.Owns(Human.apdat_) ||
            !IsResident(__instance)) return;
        __result *= g.move.Value;
    }

    private static void SpendStamina(Human __instance, ref int __0)
    {
        if (__0 > 0 && Live is { } g && g.keepStamina.Enabled && g.Owns(Human.apdat_) &&
            IsFriendlyShikigami(__instance)) __0 = 0;
    }

    private static bool IsResident(Human human) =>
        human.type_ == Human.TYPE_RESIDENTS || human.type_ == Human.TYPE_WORKER;

    private static bool IsFriendlyShikigami(Human human) =>
        human.type_ == Human.TYPE_SHIKIGAMI || human.type_ == Human.TYPE_TOWN_SHIKIGAMI;
}
