using data;
using form;
using game;
using main;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;

namespace KairoMods;

internal sealed partial class Gameplay
{
    public override string Preview(Option action) => action == fillSupplies ? "将已有材料补至 9999" : "";

    public override long Current(Option option)
    {
        if (!Ready || AppData.GetInstance() is not { } app || !Owns(app) || app.save_ == null) return 0;
        if (option == setMoney && app.save_.lngs is { } balances && AppData.SAVEL_MONEY >= 0 &&
            AppData.SAVEL_MONEY < balances.Length) return balances[AppData.SAVEL_MONEY];
        if (option == setTickets && app.save_.ints is { } tickets && AppData.SAVEI_TICKET >= 0 &&
            AppData.SAVEI_TICKET < tickets.Length) return tickets[AppData.SAVEI_TICKET];
        return 0;
    }

    public override long Maximum(Option option) => option == setMoney ? BalanceLimit :
        option == setTickets ? TicketLimit : 0;

    public override string Execute(Option action, long? amount)
    {
        if (!Cheats || !Ready || !action.Available || BaseScreen() != nameof(GameForm) ||
            AppData.GetInstance() is not { } app || !Owns(app) || app.frmGame_ == null || app.save_ == null)
            return "当前动物园经营会话不可用";

        if (action == setMoney)
        {
            if (amount is not long value || value < 0 || value > BalanceLimit || app.save_.lngs == null ||
                AppData.SAVEL_MONEY < 0 || AppData.SAVEL_MONEY >= app.save_.lngs.Length)
                return "金钱超出可输入范围";
            app.save_.lngs[AppData.SAVEL_MONEY] = value;
            Balance = value;
            return $"当前金钱   {value:N0}";
        }
        if (action == setTickets)
        {
            if (amount is not long value || value < 0 || value > TicketLimit || app.save_.ints == null ||
                AppData.SAVEI_TICKET < 0 || AppData.SAVEI_TICKET >= app.save_.ints.Length)
                return "园区券超出可输入范围";
            app.save_.ints[AppData.SAVEI_TICKET] = (int)value;
            return $"当前园区券   {value:N0}";
        }
        if (action != fillSupplies) return "当前操作不可用";

        var game = app.frmGame_;
        int changed = FillOwned(GameForm.haveBlockAll_) + FillOwned(GameForm.haveChipAll_) + FillOwned(GameForm.haveItemAll_);
        return changed > 0 ? $"已补充 {changed} 项已有材料" : "已有材料已达到补充数量";
    }

    private static int FillOwned(Il2CppStructArray<int>? values)
    {
        int changed = 0;
        for (int i = 0; values != null && i < values.Length; i++)
        {
            if (values[i] <= 0 || values[i] >= StockLimit) continue;
            values[i] = StockLimit;
            changed++;
        }
        return changed;
    }

    private static int Scale(int amount, Option option)
    {
        if (amount <= 0 || !option.Enabled) return amount;
        return (int)Math.Min(int.MaxValue / 4L, (long)amount * option.Value);
    }

    private static int ScaleStock(int kind, int amount, Il2CppStructArray<int>? stock, Option option)
    {
        if (amount <= 0 || !option.Enabled) return amount;
        int current = stock != null && kind >= 0 && kind < stock.Length ? Math.Max(0, stock[kind]) : 0;
        long room = int.MaxValue / 4L - current;
        if (room <= 0) return 0;
        return (int)Math.Min(room, (long)amount * option.Value);
    }

    private static void AddMoney(AppData __instance, ref int __0)
    {
        if (__0 <= 0 || Live is not { } g || !g.Owns(__instance) || __instance.save_?.lngs is not { } values ||
            AppData.SAVEL_MONEY < 0 || AppData.SAVEL_MONEY >= values.Length) return;
        long current = Math.Max(0, values[AppData.SAVEL_MONEY]);
        long room = BalanceLimit - Math.Min(BalanceLimit, current);
        __0 = room <= 0 ? 0 : (int)Math.Min(room, (long)__0 * g.moneyGain.Value);
    }

    private static void SubMoney(AppData __instance, ref int __0)
    {
        if (__0 > 0 && Live is { } g && g.Owns(__instance) &&
            (g.keepMoney.Enabled || (buildDepth > 0 && g.freeBuild.Enabled))) __0 = 0;
    }

    private static void AddTicket(AppData __instance, ref int __0)
    {
        if (__0 <= 0 || Live is not { } g || !g.Owns(__instance) || __instance.save_?.ints is not { } values ||
            AppData.SAVEI_TICKET < 0 || AppData.SAVEI_TICKET >= values.Length) return;
        long room = TicketLimit - Math.Clamp(values[AppData.SAVEI_TICKET], 0, TicketLimit);
        __0 = room <= 0 ? 0 : (int)Math.Min(room, (long)__0 * g.ticketGain.Value);
    }

    private static void SubTicket(AppData __instance, ref int __0)
    {
        if (__0 > 0 && Live is { } g && g.Owns(__instance) && g.keepTickets.Enabled) __0 = 0;
    }

    private static void SpendStamina(AppData __instance, ref int __0)
    {
        if (__0 > 0 && Live is { } g && g.Owns(__instance) && g.keepStamina.Enabled) __0 = 0;
    }

    private static void AddBlock(GameForm __instance, int __0, ref int __1)
    {
        if (Live is { } g && g.Owns(__instance)) __1 = ScaleStock(__0, __1, GameForm.haveBlockAll_, g.blockGain);
    }

    private static void AddChip(GameForm __instance, int __0, ref int __1)
    {
        if (Live is { } g && g.Owns(__instance)) __1 = ScaleStock(__0, __1, GameForm.haveChipAll_, g.chipGain);
    }

    private static void AddItem(GameForm __instance, int __0, ref int __1)
    {
        if (Live is { } g && g.Owns(__instance)) __1 = ScaleStock(__0, __1, GameForm.haveItemAll_, g.itemGain);
    }

    private static void AddDigPoints(GameForm __instance, ref int __0)
    {
        if (Live is { } g && g.Owns(__instance)) __0 = Scale(__0, g.digGain);
    }

    private static void SubBlock(GameForm __instance, int __0, ref int __1)
    {
        if (__1 > 0 && Live is { } g && g.Owns(__instance) && (g.keepBlocks.Enabled ||
            (buildDepth > 0 && g.freeBuild.Enabled))) __1 = 0;
    }

    private static void SubChip(GameForm __instance, int __0, ref int __1)
    {
        if (__1 > 0 && Live is { } g && g.Owns(__instance) && (g.keepChips.Enabled ||
            (buildDepth > 0 && g.freeBuild.Enabled))) __1 = 0;
    }

    private static void SubItem(GameForm __instance, int __0, ref int __1)
    {
        if (__1 > 0 && Live is { } g && g.Owns(__instance) && (g.keepItems.Enabled ||
            (buildDepth > 0 && g.freeBuild.Enabled))) __1 = 0;
    }

    private static void SubDigPoints(GameForm __instance, ref int __0)
    {
        if (__0 > 0 && Live is { } g && g.Owns(__instance) && buildDepth > 0 && g.freeBuild.Enabled) __0 = 0;
    }

    private static void SubMedals(GameForm __instance, ref int __0)
    {
        if (__0 > 0 && Live is { } g && g.Owns(__instance) && buildDepth > 0 && g.freeBuild.Enabled) __0 = 0;
    }

    private static void Upkeep(GameForm __instance, ref int __result)
    {
        if (__result > 0 && Live is { } g && g.Owns(__instance) && g.freeUpkeep.Enabled) __result = 0;
    }

    private static void MaintenanceCost(Chip __instance, ref int __result)
    {
        if (__result > 0 && Live?.freeUpkeep.Enabled == true) __result = 0;
    }

    private static void BuildCost(Chip __instance, ref int __result)
    {
        if (__result > 0 && Live?.freeBuild.Enabled == true) __result = 0;
    }

    private static bool SkipMaintenance(GameForm __instance) =>
        Live is { } g && g.Owns(__instance) && g.freeUpkeep.Enabled;

    private static void BeginBuild(out bool __state)
    {
        __state = Live is { } g && g.freeBuild.Enabled;
        if (__state) buildDepth++;
    }

    private static void EndBuild(bool __state)
    {
        if (__state && buildDepth > 0) buildDepth--;
    }

    private static void AddLove(Animal __instance, ref int __0)
    {
        if (__0 > 0 && Live is { } g) __0 = Scale(__0, g.animalLove);
    }

    private static void SubLove(Animal __instance, ref int __0)
    {
        if (__0 > 0 && Live?.steadyAnimals.Enabled == true) __0 = 0;
    }

    private static void AddSatisfaction(Animal __instance, ref int __0)
    {
        if (__0 > 0 && Live is { } g) __0 = Scale(__0, g.animalSatisfaction);
    }

    private static void SubSatisfaction(Animal __instance, ref int __0)
    {
        if (__0 > 0 && Live?.steadyAnimals.Enabled == true) __0 = 0;
    }

    private static void AnimalMove(Animal __instance, ref double __4)
    {
        if (__4 > 0 && Live is { } g && g.animalSpeed.Enabled) __4 *= g.animalSpeed.Value;
    }

    private static void ChipExperience(Chip __instance, ref int __0)
    {
        if (__0 > 0 && Live is { } g) __0 = Scale(__0, g.facilityExp);
    }

    private static void HumanExperience(Human __instance, int __0, ref float __1)
    {
        if (__1 > 0 && Live is { } g && g.Owns(Human.apdat_) && g.staffExp.Enabled)
            __1 = Math.Min(float.MaxValue / 4, __1 * g.staffExp.Value);
    }

    private static void VisitorMove(Human __instance, ref double __4)
    {
        if (__4 > 0 && Live is { } g && g.Owns(Human.apdat_) && g.visitorSpeed.Enabled)
            __4 *= g.visitorSpeed.Value;
    }
}
