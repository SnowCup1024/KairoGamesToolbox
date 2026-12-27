using data;
using game;
using ui;
using GameForm = form.GameForm;

namespace KairoMods;

internal sealed partial class Gameplay
{
    private const long InputLimit = 999_999_999_999L;
    private const int InventoryLimit = 999_999;
    private static long ReadValue(Option option, Gameplay g) =>
        option == g.money.Set ? global::S.Money :
        option == g.points.Set ? global::S.FPoint :
        option == g.coin.Set ? global::S.CoinPoint : 0;

    public override long Current(Option option) => Ready ? ReadValue(option,this) : 0;
    public override long Maximum(Option option) => Ready ? InputLimit : 0;
    public override string Preview(Option action) => "";

    public override string Execute(Option option, long? amount)
    {
        if (!Cheats || !Ready || BaseScreen() != nameof(GameForm) || AppData.GetInstance() is not { } app ||
            app.Pointer != owner || app.frmGame_?.Pointer != form || app.save_?.Pointer != save ||
            AppData.currentSaveSlot_ != slot)
            return "当前经营会话不可用";
        if (amount is not long value || value < 0 || value > InputLimit)
            return "超出可输入范围";

        // Use the game's secure-value property and bypass award multipliers.
        if (option == money.Set) global::S.Money = value;
        else if (option == points.Set) global::S.FPoint = value;
        else if (option == coin.Set) global::S.CoinPoint = value;
        else return "当前操作不可用";
        return $"当前{option.Label[2..]}   {ReadValue(option,this):N0}";
    }

    private static bool IsOwner(AppData app, Gameplay g) => app.Pointer == g.owner;
    private static long GainLong(long delta, long current, Option option)
    {
        if (delta <= 0 || !option.Enabled) return delta;
        long room = long.MaxValue - Math.Max(0,current);
        if (room < delta) return delta;
        return delta > room / option.Value ? room : delta * option.Value;
    }

    // Never turn a positive reward into a debit or overflow the game's signed counter.
    private static int GainInt(int delta, Option option, int limit = int.MaxValue/2, int current = 0)
    {
        if (delta <= 0 || !option.Enabled || current < 0) return delta;
        long room = (long)limit - current;
        return room < delta ? delta : (int)Math.Min(room,(long)delta * option.Value);
    }

    private static void AddWallet(ref long delta, long balance, Wallet wallet)
    {
        if (delta < 0 && wallet.Keep.Enabled) delta = 0;
        else if (delta > 0) delta = GainLong(delta,balance,wallet.Gain);
    }

    private static void AddMoney(AppData __instance, ref long __0)
    {
        if (Live is { } g && IsOwner(__instance,g))
            AddWallet(ref __0,global::S.Money,g.money);
    }
    private static void AddPoints(AppData __instance, ref long __0)
    {
        if (Live is { } g && IsOwner(__instance,g))
            AddWallet(ref __0,global::S.FPoint,g.points);
    }
    private static void AddCoins(AppData __instance, ref long __0)
    {
        if (Live is { } g && IsOwner(__instance,g))
            AddWallet(ref __0,global::S.CoinPoint,g.coin);
    }
    private static void SubMoney(AppData __instance, ref long __0)
    {
        if (__0 > 0 && Live is { } g && IsOwner(__instance,g) && g.money.Keep.Enabled) __0 = 0;
    }
    private static void SubPoints(AppData __instance, ref long __0)
    {
        if (__0 > 0 && Live is { } g && IsOwner(__instance,g) && g.points.Keep.Enabled) __0 = 0;
    }
    private static void SubCoins(AppData __instance, ref long __0)
    {
        if (__0 > 0 && Live is { } g && IsOwner(__instance,g) && g.coin.Keep.Enabled) __0 = 0;
    }

    private static void AddMaterial(MaterialData __instance, int __0, ref int __1)
    {
        if (Live is not { } g || !g.material.Enabled || __instance.stock_ is not { } stocks ||
            __0 < 0 || __0 >= stocks.Length) return;
        __1 = GainInt(__1,g.material,InventoryLimit,stocks[__0]);
    }
    private static void SubMaterial(ref int __1)
    {
        if (__1 > 0 && Live?.keepMaterial.Enabled == true) __1 = 0;
    }
    private static void AddItem(ItemData __instance, ref int __0)
    {
        if (Live is { } g && g.item.Enabled)
            __0 = GainInt(__0,g.item,InventoryLimit,__instance.GetStock());
    }
    private static void SubItem(ref int __0)
    {
        if (__0 > 0 && Live?.keepItem.Enabled == true) __0 = 0;
    }
    private static void AddDeco(DecoData __instance, ref int __0)
    {
        if (Live is { } g && g.deco.Enabled)
            __0 = GainInt(__0,g.deco,InventoryLimit,__instance.Stock);
    }
    private static bool SubDeco() => Live?.keepDeco.Enabled != true;

    private static void Walk(Human __instance, ref float __result)
    {
        if (Live is { } g && g.walk.Enabled && __instance.type_ == Human.TYPE_STAFF)
            __result *= g.walk.Value;
    }
    private static void Cooking(Human __instance, ref int __result)
    {
        if (Live is { } g && __instance.type_ == Human.TYPE_STAFF)
            __result = GainInt(__result,g.cooking);
    }
    private static void Training(Character __instance, int __0, ref int __1)
    {
        if (Live is not { } g || !g.training.Enabled || __instance.status_ == null ||
            __0 < 0 || __0 >= __instance.status_.Length) return;
        __1 = GainInt(__1,g.training,__instance.MaxStatus,__instance.GetStatus(__0));
    }
    private static void Help(Character __instance, ref int __0)
    {
        if (Live is { } g && !__instance.IsMaxHelpLevel)
            __0 = GainInt(__0,g.help,int.MaxValue/2,__instance.HelpExp);
    }
    private static void SpendEnergy(ref int __0)
    {
        if (__0 > 0 && Live?.energy.Enabled == true) __0 = 0;
    }
    private static void RecoverEnergy(Character __instance, ref int __0)
    {
        if (Live is { } g) __0 = GainInt(__0,g.rest,__instance.MaxEnergy,__instance.Energy);
    }
    private static void AddHearts(Character __instance, ref int __0)
    {
        if (Live is { } g && !__instance.IsMaxHeartPoint())
            __0 = GainInt(__0,g.hearts,int.MaxValue/2,__instance.HeartPoint);
    }
    private static void SubHearts(ref int __0)
    {
        if (__0 > 0 && Live?.keepHearts.Enabled == true) __0 = 0;
    }
    private static void Satisfaction(Character __instance, ref int __0)
    {
        if (Live is { } g && __instance.type_ != Character.TYPE_STAFF)
            __0 = GainInt(__0,g.satisfaction,int.MaxValue/2,__instance.Satisfaction);
    }
    private static void Favor(Character __instance, ref int __0)
    {
        if (Live is { } g && !__instance.IsMaxShopLikeLevel)
            __0 = GainInt(__0,g.favor);
    }
    private static void Fever(AppData __instance, ref int __0)
    {
        if (Live is { } g && IsOwner(__instance,g))
            __0 = GainInt(__0,g.fever,__instance.GetFeverLimit(),global::S.Fever);
    }

    private static void Remake(Menu __instance, int __0, ref int __1)
    {
        if (Live is { } g && g.remake.Enabled && __instance.remakeParam_ != null &&
            __0 >= 0 && __0 < __instance.remakeParam_.Length)
            __1 = GainInt(__1,g.remake,int.MaxValue/2,__instance.remakeParam_[__0]);
    }
    private static void Sales(Menu __instance, ref int __0)
    {
        if (Live is { } g) __0 = GainInt(__0,g.sales,int.MaxValue/2,__instance.salesGauge_);
    }
    private static void SubGoods(map.Building __instance, ref int __0)
    {
        if (__0 > 0 && Live?.keepGoods.Enabled == true &&
            (__instance.Model?.type_ == ChipModel.TYPE_SHOW_CASE || __instance.ModelId == ChipModel.ID_GIFT_SHOP))
            __0 = 0;
    }

    private static void BuildPrice(ref int __result)
    {
        if (__result > 0 && Live?.freeBuild.Enabled == true) __result = 0;
    }
    private static void InvestCost(ref Cost __result)
    {
        if (__result.Value > 0 && Live?.freeInvest.Enabled == true) __result = new Cost(__result.Type,0);
    }
    private static void ExploreCost(ref Cost __result)
    {
        if (__result.Value > 0 && Live?.freeExplore.Enabled == true) __result = new Cost(__result.Type,0);
    }
    private static void ImproveCost(ref int __result)
    {
        if (__result > 0 && Live?.freeImprove.Enabled == true) __result = 0;
    }
}

