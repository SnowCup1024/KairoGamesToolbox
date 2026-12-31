using data;
using game;
using main;

namespace KairoMods;

internal sealed partial class Gameplay
{
    private static int Gain(int amount, Option option, int current = 0, int maximum = int.MaxValue / 2)
    {
        if (amount <= 0 || !option.Enabled || current < 0) return amount;
        long room = (long)maximum - current;
        if (room < amount) return amount;
        return (int)Math.Min(room, (long)amount * option.Value);
    }

    private static long Gain(long amount, long current, long maximum, Option option)
    {
        if (amount <= 0 || !option.Enabled || current < 0) return amount;
        long room = maximum - current;
        if (room < amount) return amount;
        return amount > room / option.Value ? room : amount * option.Value;
    }

    private static void AddMoney(AppData __instance, ref long __0)
    {
        if (Live is not { } g || !g.Owns(__instance)) return;
        if (__0 < 0 && g.keepMoney.Enabled) { __0 = 0; return; }
        if (__0 > 0) __0 = Gain(__0, Money(__instance), Math.Max(Money(__instance), MoneyLimit), g.moneyGain);
    }

    private static void SubMoney(AppData __instance, ref int __0)
    {
        if (__0 > 0 && Live is { } g && g.Owns(__instance) && g.keepMoney.Enabled) __0 = 0;
    }

    private static void PopularGain(UserData __instance, ref int __0, out bool __state)
    {
        __state = false;
        if (popularGainDepth > 0 || Live is not { } g || AppData.GetInstance() is not { } app ||
            !g.Owns(__instance, app)) return;
        popularGainDepth++;
        __state = true;
        __0 = Gain(__0, g.popularGain, __instance.Get_townPopularPoint(), PointLimit);
    }

    private static Exception? EndPopularGain(Exception? __exception, bool __state)
    {
        if (__state && popularGainDepth > 0) popularGainDepth--;
        return __exception;
    }

    private static void AddResearch(UserData __instance, int __0, ref int __1)
    {
        if (Live is not { } g || AppData.GetInstance() is not { } app || !g.Owns(__instance, app)) return;
        __1 = Gain(__1, g.researchGain, __instance.Get_researchPoint(__0));
    }

    private static void SubResearch(UserData __instance, int __0, ref int __1)
    {
        if (__1 > 0 && Live is { } g && g.keepResearch.Enabled && AppData.GetInstance() is { } app &&
            g.Owns(__instance, app)) __1 = 0;
    }

    private static bool FreeMagicPot(UserData __instance, MagicPotRecipeData __0) =>
        !(Live is { } g && g.keepMagicPot.Enabled && AppData.GetInstance() is { } app && g.Owns(__instance, app));

    private static void AddItem(ItemData __instance, ref int __0)
    {
        if (__0 <= 0 || Live is not { } g || !g.itemGain.Enabled || AppData.GetInstance() is not { } app ||
            !g.Owns(__instance, app)) return;
        __0 = Gain(__0, g.itemGain, __instance.Get_haveNum(), __instance.stockMax_);
    }

    private static void BeginDefaultItemGain(ItemData __instance, out int __state)
    {
        __state = -1;
        if (Live is { } g && g.itemGain.Enabled && AppData.GetInstance() is { } app && g.Owns(__instance, app))
            __state = __instance.Get_haveNum();
    }

    private static void FinishDefaultItemGain(ItemData __instance, int __state)
    {
        if (__state < 0 || Live is not { } g || !g.itemGain.Enabled ||
            AppData.GetInstance() is not { } app || !g.Owns(__instance, app)) return;
        int current = __instance.Get_haveNum();
        int maximum = __instance.stockMax_;
        if (current <= __state || maximum <= current) return;
        long target = Math.Min(maximum, (long)__state + g.itemGain.Value);
        if (current < target) __instance.Set_haveNum((int)target);
    }

    private static bool SubItem(ItemData __instance) =>
        !(Live is { } g && g.keepItems.Enabled && AppData.GetInstance() is { } app && g.Owns(__instance, app));

    private static void AddExperience(CharacterData __instance, ref int __0)
    {
        if (__0 <= 0 || Live is not { } g || !g.heroExp.Enabled || AppData.GetInstance() is not { } app ||
            !g.Owns(__instance, app)) return;
        var character = __instance.Get_charaObj();
        if (character == null || !character.Is_userTeam()) return;
        __0 = Gain(__0, g.heroExp);
    }

    private static void Damage(Character2? __0, Character2? __1, ref int __2)
    {
        if (__2 <= 0 || __0 == null || __1 == null || Live is not { } g || AppData.GetInstance() is not { } app ||
            !Character2.Is_battleChara(__0) || !Character2.Is_battleChara(__1)) return;

        bool attackerIsOurs = g.OwnsBattleMember(__0, app);
        bool targetIsOurs = g.OwnsBattleMember(__1, app);
        if (targetIsOurs && g.battleGuard.Enabled) { __2 = 0; return; }
        if (attackerIsOurs && !targetIsOurs) __2 = Gain(__2, g.battleDamage);
    }

    private static void Recover(ref int __0, Character2? __1)
    {
        if (__0 <= 0 || __1 == null || Live is not { } g || !g.battleRecovery.Enabled ||
            AppData.GetInstance() is not { } app || !g.OwnsBattleMember(__1, app)) return;
        __0 = Gain(__0, g.battleRecovery, __1.Get_hp(), __1.Get_hpMax());
    }
}

internal static class GameInfo
{
    public const string Id = "snowcup.kairomods.dungeonvillage2";
    public const string Process = "KairoGames.exe";
    public const string Title = "冒险村物语2";
    public const int Height = 920;
}
