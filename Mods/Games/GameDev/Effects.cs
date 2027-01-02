using form;

namespace KairoMods;

internal sealed partial class Gameplay
{
    private readonly record struct MoneyState(bool Valid, int Before, int Session);
    private static void MoneyBefore(GameForm __instance, out MoneyState __state)
    {
        bool outer = moneyDepth++ == 0;
        var g = Live;
        __state = outer && g != null && g.Owns(__instance)
            ? new(true, GameForm.Shikin, g.Session) : default;
    }
    private static void MoneyAfter(GameForm __instance, MoneyState __state)
    {
        if (!__state.Valid || Live is not { } g || g.Session != __state.Session || !g.Owns(__instance)) return;
        int current = GameForm.Shikin;
        long delta = (long)current - __state.Before;
        if (delta < 0 && g.keepMoney.Enabled) GameForm.Shikin = __state.Before;
        else if (delta > 0 && g.income.Enabled && current < BalanceLimit)
            GameForm.Shikin = (int)Math.Min(BalanceLimit, current + delta * (g.income.Value - 1L));
    }
    private static void MoneyExit() => moneyDepth = Math.Max(0, moneyDepth - 1);
    private static void Popularity(GameForm __instance, ref int __1)
    {
        bool outer = popularityDepth++ == 0;
        if (outer && __1 > 0 && Live is { } g && g.promotion.Enabled && g.Owns(__instance))
            __1 = (int)Math.Min(int.MaxValue / 2L, (long)__1 * g.promotion.Value);
    }
    private static void PopularityExit() => popularityDepth = Math.Max(0, popularityDepth - 1);
}
