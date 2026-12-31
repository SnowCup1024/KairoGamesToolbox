using data;
using form;
using game;
using HarmonyLib;
using main;
using CityPoint = game.Point;
using StockPrice = game.Owner.StockPrice;

namespace KairoMods;

internal sealed partial class Gameplay
{
    public override long Current(Option option) => Ready && option == setMoney &&
        AppData.GetInstance() is { } app && Owns(app) ? app.GetMoney() : 0;

    public override long Maximum(Option option) => Ready && option == setMoney &&
        AppData.GetInstance() is { } app && Owns(app) ? Math.Max(0, AppData.MONEY_MAX) : 0;

    public override string Preview(Option action) => "";

    public override string Execute(Option action, long? amount)
    {
        if (!Cheats || !Ready || !action.Available || BaseScreen() != nameof(GameForm) ||
            AppData.GetInstance() is not { } app || !Owns(app))
            return "当前城市经营会话不可用";

        if (action != setMoney) return "当前操作不可用";
        long maximum = Math.Max(0, AppData.MONEY_MAX);
        if (amount is not long value || value < 0 || value > maximum) return "金额超出当前上限";
        manualMoneyDepth++;
        try { app.SetMoney(value); }
        finally { manualMoneyDepth--; }
        Balance = app.GetMoney();
        return $"当前金钱   {Balance:N0}";
    }

    private static long ScaleLong(long delta, long current, long maximum, Option option)
    {
        if (delta <= 0 || !option.Enabled || current < 0 || current >= maximum) return delta;
        long room = maximum - current;
        return delta > room / option.Value ? room : delta * option.Value;
    }

    private static int ScaleInt(int delta, Option option)
    {
        if (delta <= 0 || !option.Enabled) return delta;
        return (int)Math.Min(int.MaxValue / 2L, (long)delta * option.Value);
    }

    private static void AddMoney(AppData __instance, ref long __0)
    {
        if (Live is not { } g || !g.Owns(__instance)) return;
        if (__0 < 0 && g.keepMoney.Enabled) __0 = 0;
        else __0 = ScaleLong(__0, __instance.GetMoney(), Math.Max(0, AppData.MONEY_MAX), g.moneyGain);
    }

    private static void SetMoney(AppData __instance, ref long __0)
    {
        if (manualMoneyDepth == 0 && __0 < __instance.GetMoney() &&
            Live is { } g && g.Owns(__instance) && g.keepMoney.Enabled)
            __0 = __instance.GetMoney();
    }

    private static void AddPoints(CityPoint __instance, ref int __0)
    {
        if (Live is not { } g || AppData.GetInstance() is not { } app || !g.Owns(app)) return;
        if (__0 < 0 && g.keepPoints.Enabled) __0 = 0;
        else __0 = ScaleInt(__0, g.pointGain);
    }

    private static void AddItem(Item __instance, ref int __0)
    {
        if (Live is not { } g || AppData.GetInstance() is not { } app || !g.Owns(app)) return;
        if (__0 < 0 && g.keepItems.Enabled) __0 = 0;
        else if (__0 > 0 && g.itemGain.Enabled)
        {
            long room = (long)int.MaxValue - __instance.haveNum_;
            __0 = room <= 0 ? 0 : (int)Math.Min(room, (long)__0 * g.itemGain.Value);
        }
    }

    private static void Happiness(Citizen __instance, ref int __0)
    {
        if (__0 > 0 && Live is { } g && AppData.GetInstance() is { } app && g.Owns(app))
            __0 = ScaleInt(__0, g.happinessGain);
    }

    private static void Satisfaction(PreCitizen __instance, ref int __0)
    {
        if (__0 > 0 && Live is { } g && AppData.GetInstance() is { } app && g.Owns(app))
            __0 = ScaleInt(__0, g.satisfactionGain);
    }

    private static void AddStocks(StockPrice __instance, ref int __0)
    {
        if (Live is not { } g || AppData.GetInstance() is not { } app || !g.Owns(app)) return;
        if (__0 < 0 && g.keepStocks.Enabled)
        {
            __0 = 0;
            return;
        }
        if (__0 <= 0 || !g.stockGain.Enabled) return;
        int current = __instance.haveStockNum_;
        int maximum = __instance.GetHaveStockMax();
        if (maximum > current)
            __0 = (int)Math.Min(maximum - (long)current, (long)__0 * g.stockGain.Value);
    }

    private static void Upkeep(Map __instance, ref int __result)
    {
        if (__result > 0 && Live is { } g && g.freeUpkeep.Enabled &&
            AppData.GetInstance() is { } app && g.Owns(app) && app.frmGame_?.map_?.Pointer == __instance.Pointer)
            __result = 0;
    }

    private static void Build(GameForm __instance, ref int __3)
    {
        if (Live is { } g && g.freeBuild.Enabled && AppData.GetInstance() is { } app && g.Owns(app))
            __3 = 0;
    }

    private static void LayerCost(GameForm __instance, ref int __result)
    {
        if (__result > 0 && Live is { } g && g.freeBuild.Enabled &&
            AppData.GetInstance() is { } app && g.Owns(app)) __result = 0;
    }
}
