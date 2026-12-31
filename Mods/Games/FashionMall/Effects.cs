using data;
using game;
using savedata;
using ui;

namespace KairoMods;

internal sealed partial class Gameplay
{
    private static long GainWallet(long delta, long current, Option option, long limit = WalletLimit)
    {
        if (delta <= 0 || !option.Enabled || current < 0) return delta;
        if (current >= limit) return 0;
        long room = limit - current;
        return delta > room / option.Value ? room : delta * option.Value;
    }

    private static void AddMoney(AppData __instance, ref long __0)
    {
        if (Live is not { } g || !g.Owns(__instance)) return;
        __0 = GainWallet(__0, Read(__instance, SaveData.SAVEL_MONEY), g.money);
    }

    private static void SubMoney(AppData __instance, ref long __0)
    {
        if (__0 > 0 && Live is { } g && g.Owns(__instance) && g.keepMoney.Enabled) __0 = 0;
    }

    private static void AddPoint(AppData __instance, ref long __0)
    {
        if (Live is not { } g || !g.Owns(__instance)) return;
        __0 = GainWallet(__0, Read(__instance, SaveData.SAVEL_POINT), g.points);
    }

    private static void SubPoint(AppData __instance, ref long __0)
    {
        if (__0 > 0 && Live is { } g && g.Owns(__instance) && g.keepPoint.Enabled) __0 = 0;
    }

    private static void BuildPrice(ref int __result)
    {
        if (__result > 0 && Live is { } g && g.freeBuild.Enabled && OwnsCurrent(g)) __result = 0;
    }

    private static void InvestCost(ref int __result)
    {
        if (__result > 0 && Live is { } g && g.freeInvest.Enabled && OwnsCurrent(g)) __result = 0;
    }

    private static void Upkeep(AppData __instance, ref int __result)
    {
        if (__result > 0 && Live is { } g && g.freeUpkeep.Enabled && g.Owns(__instance)) __result = 0;
    }

    private static void ItemPrice(ItemData __instance, ref int __result)
    {
        if (__result > 0 && Live is { } g && g.freeItems.Enabled && OwnsItem(__instance, g)) __result = 0;
    }

    private static bool OwnsItem(ItemData item, Gameplay g) => ItemData.apdat_ != null && g.Owns(ItemData.apdat_);

    private static int Gain(int delta, Option option, int room)
    {
        if (delta <= 0 || !option.Enabled) return delta;
        if (room <= 0) return 0;
        return (int)Math.Min(room, (long)delta * option.Value);
    }

    private static void AddItem(ItemData __instance, ref int __0)
    {
        if (__0 <= 0 || Live is not { } g || !g.items.Enabled || !OwnsItem(__instance, g)) return;
        int room = Math.Max(0, InventoryLimit - __instance.GetStock());
        __0 = Gain(__0, g.items, room);
    }

    private static void SubItem(ItemData __instance, ref int __0)
    {
        if (__0 > 0 && Live is { } g && g.keepItems.Enabled && OwnsItem(__instance, g)) __0 = 0;
    }

    private static void MakeCost(ClothesData __instance, ref int __result)
    {
        if (__result > 0 && Live is { } g && g.freeMake.Enabled && OwnsClothes(__instance, g)) __result = 0;
    }

    private static bool OwnsClothes(ClothesData clothes, Gameplay g) =>
        ClothesData.apdat_ != null && g.Owns(ClothesData.apdat_);

    private static void SubClothes(ClothesData __instance, ref int __0)
    {
        if (__0 > 0 && Live is { } g && g.keepClothes.Enabled && OwnsClothes(__instance, g)) __0 = 0;
    }

    private static void AddQuality(ClothesData __instance, ref int __0)
    {
        if (__0 <= 0 || Live is not { } g || !g.quality.Enabled || !OwnsClothes(__instance, g)) return;
        __0 = Gain(__0, g.quality, Math.Max(0, __instance.GetQualityMax() - __instance.quality_));
    }

    private static void AddPopularity(ClothesData __instance, ref int __0)
    {
        if (__0 <= 0 || Live is not { } g || !g.popularity.Enabled || !OwnsClothes(__instance, g)) return;
        __0 = Gain(__0, g.popularity, Math.Max(0, ClothesData.POPULAR_MAX - __instance.popular_));
    }

    private static void AddSales(ClothesData __instance, ref int __0)
    {
        if (__0 <= 0 || Live is not { } g || !g.sales.Enabled || !OwnsClothes(__instance, g)) return;
        int room = Math.Max(0, int.MaxValue / 2 - __instance.sell_);
        __0 = Gain(__0, g.sales, room);
    }

    private static void AddStatus(Character __instance, int __0, ref int __1)
    {
        if (__1 <= 0 || __instance.type_ != Character.TYPE_STAFF || Live is not { } g ||
            !g.staff.Enabled || !OwnsCurrent(g) || __instance.status_ == null ||
            __0 < 0 || __0 >= __instance.status_.Length) return;
        __1 = Gain(__1, g.staff, Math.Max(0, __instance.MaxStatus - __instance.GetStatus(__0)));
    }

    private static bool OwnsCurrent(Gameplay g) => AppData.GetInstance() is { } app && g.Owns(app);

    private static void Walk(Human __instance, ref float __result)
    {
        if (__result <= 0 || Live is not { } g || !OwnsCurrent(g) || __instance.GetCharacter() is not { } c) return;
        var option = c.type_ == Character.TYPE_STAFF ? g.staffWalk :
            c.type_ == Character.TYPE_CUSTOMER ? g.customerWalk : null;
        if (option?.Enabled == true) __result *= option.Value;
    }
}
