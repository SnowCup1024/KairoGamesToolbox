using data;
using form;
using game;
using main;

namespace KairoMods;

internal sealed partial class Gameplay
{
    public override long Current(Option option)
    {
        if (!Ready || AppData.GetInstance() is not { } app || !Owns(app)) return 0;
        if (option == setMoney && app.save_?.lngs is { } balances && AppData.SAVEL_MONEY >= 0 &&
            AppData.SAVEL_MONEY < balances.Length)
            return balances[AppData.SAVEL_MONEY];
        if (option == setResearch && AppData.udat_ != null)
            return AppData.udat_.Get_researchPoint(UserData.RESEARCHP_ANIMAL);
        if (option == setTicketPrice && AppData.udat_ != null)
            return AppData.udat_.Get_ticketPrice();
        return 0;
    }

    public override long Maximum(Option option) => option == setTicketPrice ? TicketPriceLimit : BalanceLimit;
    public override string Preview(Option action) => "";

    public override string Execute(Option action, long? amount)
    {
        if (!Cheats || !Ready || !action.Available || BaseScreen() != nameof(GameForm) ||
            AppData.GetInstance() is not { } app || !Owns(app) || AppData.udat_ == null)
            return "当前动物园会话不可用";

        long maximum = Maximum(action);
        if (amount is not long value || value < 0 || value > maximum)
            return "数值超出可输入范围";

        if (action == setMoney && app.save_?.lngs is { } balances && AppData.SAVEL_MONEY >= 0 &&
            AppData.SAVEL_MONEY < balances.Length)
        {
            balances[AppData.SAVEL_MONEY] = value;
            Balance = value;
            return $"当前金钱   {value:N0}";
        }
        if (action == setResearch)
        {
            AppData.udat_.Set_researchPoint(UserData.RESEARCHP_ANIMAL, (int)value);
            return $"动物研究点   {value:N0}";
        }
        if (action == setTicketPrice)
        {
            int current = AppData.udat_.Get_ticketPrice();
            AppData.udat_.Add_ticketPrice((int)value - current);
            return $"当前门票价格   {AppData.udat_.Get_ticketPrice():N0}";
        }
        return "当前操作不可用";
    }

    private static long GainLong(long amount, long current, Option option)
    {
        if (amount <= 0 || !option.Enabled || current < 0 || current >= BalanceLimit) return amount;
        long room = BalanceLimit - current;
        return amount > room / option.Value ? room : amount * option.Value;
    }

    private static int ScaleInt(int amount, Option option)
    {
        if (amount <= 0 || !option.Enabled || amount >= int.MaxValue / 2) return amount;
        return (int)Math.Min(int.MaxValue / 2L, (long)amount * option.Value);
    }

    private static void AddMoney(AppData __instance, ref long __0)
    {
        if (Live is not { } g || !g.Owns(__instance) || __instance.save_?.lngs is not { } balances ||
            AppData.SAVEL_MONEY < 0 || AppData.SAVEL_MONEY >= balances.Length)
            return;
        __0 = GainLong(__0, balances[AppData.SAVEL_MONEY], g.moneyGain);
    }

    private static void SubMoney(AppData __instance, ref int __0)
    {
        if (__0 > 0 && Live is { } g && g.Owns(__instance) &&
            (g.keepMoney.Enabled || buildingDepth > 0 && g.freeBuild.Enabled))
            __0 = 0;
    }

    private static void BuildCost(ref int __0)
    {
        if (__0 > 0 && buildingDepth > 0 && Live is { } g && g.freeBuild.Enabled &&
            g.Owns(AppData.GetInstance()))
            __0 = 0;
    }

    private static void AddResearch(UserData __instance, int __0, ref int __1)
    {
        if (__1 > 0 && Live is { } g && g.Owns(__instance)) __1 = ScaleInt(__1, g.researchGain);
    }

    private static void SubResearch(UserData __instance, int __0, ref int __1)
    {
        if (__1 > 0 && Live is { } g && g.Owns(__instance) && g.keepResearch.Enabled) __1 = 0;
    }

    private static void AddPopularity(UserData __instance, ref int __0)
    {
        if (__0 > 0 && Live is { } g && g.Owns(__instance)) __0 = ScaleInt(__0, g.popularityGain);
    }

    private static void AddTicketPrice(UserData __instance, ref int __0)
    {
        if (__0 > 0 && Live is { } g && g.Owns(__instance)) __0 = ScaleInt(__0, g.ticketGain);
    }

    private static void AddItem(ItemData __instance, ref int __0)
    {
        if (__0 > 0 && Live is { } g && g.Owns(ItemData.apdat_)) __0 = ScaleInt(__0, g.itemGain);
    }

    private static void SubItem(ItemData __instance, ref int __0)
    {
        if (__0 > 0 && Live is { } g && g.Owns(ItemData.apdat_) && g.keepItems.Enabled) __0 = 0;
    }

    private static void ItemPrice(ItemData __instance, bool __0, ref int __result)
    {
        if (__0 && __result > 0 && Live is { } g && g.freeItems.Enabled && g.Owns(ItemData.apdat_))
            __result = 0;
    }

    private static void AddAnimalResearch(AnimalData __instance, ref int __0)
    {
        if (__0 > 0 && Live is { } g && g.Owns(AnimalData.apdat_)) __0 = ScaleInt(__0, g.animalResearch);
    }

    private static void AddExplore(AnimalData __instance, ref int __0)
    {
        if (__0 > 0 && Live is { } g && g.Owns(AnimalData.apdat_)) __0 = ScaleInt(__0, g.exploreGain);
    }

    private static void AddFriendship(Character2 __instance, ref int __0)
    {
        if (__0 > 0 && Live is { } g && g.Owns(Character2.apdat_)) __0 = ScaleInt(__0, g.friendshipGain);
    }

    private static void BuildPrice(TenantData __instance, ref int __result)
    {
        if (__result > 0 && Live is { } g && g.freeBuild.Enabled && g.Owns(TenantData.apdat_))
            __result = 0;
    }

    private static void BeginBuild(out bool __state)
    {
        __state = Live is { } g && g.freeBuild.Enabled && g.Owns(AppData.GetInstance());
        if (__state) buildingDepth++;
    }

    private static void EndBuild(bool __state)
    {
        if (__state && buildingDepth > 0) buildingDepth--;
    }
}
