using data;
using form;
using game;
using main;

namespace KairoMods;

internal sealed partial class Gameplay
{
    private static long ScaleLong(long amount, long current, Option option)
    {
        if (amount <= 0 || !option.Enabled || current < 0 || current >= BalanceLimit) return amount;
        long room = BalanceLimit - current;
        return amount > room / option.Value ? room : amount * option.Value;
    }

    private static int ScaleInt(int amount, Option option)
    {
        if (amount <= 0 || !option.Enabled) return amount;
        return amount > int.MaxValue / option.Value ? int.MaxValue : amount * option.Value;
    }

    public override long Current(Option option)
    {
        if (!Ready || AppData.GetInstance() is not { } app || !Owns(app) || app.save_?.lngs is not { } values)
            return 0;
        if (option == setMoney && AppData.SAVEL_MONEY >= 0 && AppData.SAVEL_MONEY < values.Length)
            return values[AppData.SAVEL_MONEY];
        return Balance;
    }

    public override long Maximum(Option option) => BalanceLimit;
    public override string Preview(Option action) => "修改会写入当前经营存档";

    public override string Execute(Option action, long? amount)
    {
        if (!Cheats || !Ready || !action.Available || BaseScreen() != nameof(GameForm) ||
            AppData.GetInstance() is not { } app || !Owns(app) || app.save_?.lngs is not { } values)
            return "当前球场存档不可用";
        if (action != setMoney || amount is not long value || value < 0 || value > BalanceLimit ||
            AppData.SAVEL_MONEY < 0 || AppData.SAVEL_MONEY >= values.Length)
            return "金钱数值超出可输入范围";

        values[AppData.SAVEL_MONEY] = value;
        Balance = value;
        return $"当前金钱 {value:N0}";
    }

    private static void AddMoney(AppData __instance, ref long __0)
    {
        if (Live is not { } game || !game.Owns(__instance) || __instance.save_?.lngs is not { } values ||
            AppData.SAVEL_MONEY < 0 || AppData.SAVEL_MONEY >= values.Length) return;
        __0 = ScaleLong(__0, values[AppData.SAVEL_MONEY], game.income);
    }

    private static void SubMoney(AppData __instance, ref int __0)
    {
        if (__0 > 0 && Live is { } game && game.Owns(__instance) && game.keepMoney.Enabled) __0 = 0;
    }

    private static bool PayBuild(AppData __instance, ref bool __result)
    {
        if (buildDepth > 0 && Live is { } game && game.freeBuild.Enabled && game.Owns(__instance))
        {
            __result = true;
            return false;
        }
        return true;
    }

    private static void ItemPrice(ItemData __instance, bool __0, int __1, ref int __result)
    {
        if (__0 && __result > 0 && Live is { } game && game.freeItems.Enabled &&
            AppData.GetInstance() is { } app && game.Owns(app)) __result = 0;
    }

    private static void PlayPrice(Character2 __instance, Course __0, ref int __result)
    {
        if (__result <= 0 || Live is not { } game || AppData.GetInstance() is not { } app || !game.Owns(app) ||
            !__instance.Is_objTypeGuest()) return;
        __result = game.freeRounds.Enabled ? 0 : ScaleInt(__result, game.courseFee);
    }

    private static void ShotDistance(Character2 __instance, ref int __result)
    {
        if (__result > 0 && Live is { } game && game.shotDistance.Enabled &&
            AppData.GetInstance() is { } app && game.Owns(app) && __instance.Is_objTypeGuest())
            __result = ScaleInt(__result, game.shotDistance);
    }

}
