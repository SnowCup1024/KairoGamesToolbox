using data;
using game;
using HarmonyLib;
using main;

namespace KairoMods;

internal sealed partial class Gameplay
{
    private static int GainInt(int amount, Option? option, int current = 0, int maximum = int.MaxValue / 2)
    {
        if (amount <= 0 || option?.Enabled != true || current < 0) return amount;
        long room = (long)maximum - current;
        if (room < amount) return amount;
        return (int)Math.Min(room, (long)amount * option.Value);
    }

    private static long GainLong(long amount, long current, long maximum, Option option)
    {
        if (amount <= 0 || !option.Enabled || current < 0) return amount;
        long room = maximum - current;
        if (room < amount) return amount;
        return amount > room / option.Value ? room : amount * option.Value;
    }

    private static bool Keep(ref int amount, Option option)
    {
        if (amount <= 0 || !option.Enabled) return false;
        amount = 0;
        return true;
    }

    private static void AddMoney(AppData __instance, ref long __0)
    {
        if (Live is not { } g || !g.Owns(__instance)) return;
        if (__0 < 0 && g.money.Keep.Enabled) { __0 = 0; return; }
        if (__0 > 0)
            __0 = GainLong(__0, __instance.GetMoney(),
                Math.Max(__instance.GetMoney(), Math.Min(MoneyLimit, __instance.GetMoneyMax())), g.money.Gain);
    }

    private static void SubMoney(AppData __instance, ref long __0)
    {
        if (__0 > 0 && Live is { } g && g.Owns(__instance) && g.money.Keep.Enabled) __0 = 0;
    }

    private static void AddFriends(AppData __instance, ref int __0)
    {
        if (Live is not { } g || !g.Owns(__instance)) return;
        if (__0 < 0 && g.friends.Keep.Enabled) { __0 = 0; return; }
        __0 = GainInt(__0, g.friends.Gain, __instance.GetFriendPoint(), CounterLimit);
    }

    private static void SubFriends(AppData __instance, ref int __0)
    {
        if (__0 > 0 && Live is { } g && g.Owns(__instance) && g.friends.Keep.Enabled) __0 = 0;
    }

    private static void AddResearch(AppData __instance, ref int __0)
    {
        if (Live is not { } g || !g.Owns(__instance)) return;
        if (__0 < 0 && g.research.Keep.Enabled) { __0 = 0; return; }
        __0 = GainInt(__0, g.research.Gain, __instance.GetResearchPoint(),
            Math.Max(__instance.GetResearchPoint(), __instance.GetResearchPointMax()));
    }

    private static void SubResearch(AppData __instance, ref int __0)
    {
        if (__0 > 0 && Live is { } g && g.Owns(__instance) && g.research.Keep.Enabled) __0 = 0;
    }

    private static void AddStamina(AppData __instance, ref int __0)
    {
        if (Live is not { } g || !g.Owns(__instance)) return;
        if (__0 < 0 && g.keepStamina.Enabled) { __0 = 0; return; }
        __0 = GainInt(__0, g.stamina, __instance.GetStamina(),
            Math.Max(__instance.GetStamina(), __instance.GetStaminaMax()));
    }

    private static void SubStamina(AppData __instance, ref int __0)
    {
        if (__0 > 0 && Live is { } g && g.Owns(__instance) && g.keepStamina.Enabled) __0 = 0;
    }

    private static void AddHeroStamina(Human __instance, ref int __0)
    {
        if (Live is not { } g || AppData.GetInstance() is not { } app || !g.Owns(__instance, app)) return;
        if (__0 < 0 && g.keepStamina.Enabled) { __0 = 0; return; }
        __0 = GainInt(__0, g.stamina, __instance.stamina_, __instance.GetStaminaLimit());
    }

    private static void SubHeroStamina(Human __instance, ref int __0)
    {
        if (__0 > 0 && Live is { } g && AppData.GetInstance() is { } app &&
            g.Owns(__instance, app) && g.keepStamina.Enabled) __0 = 0;
    }

    private static void BaseExperience(AppData __instance, ref int __0)
    {
        if (Live is { } g && g.Owns(__instance))
            __0 = GainInt(__0, g.baseExp, __instance.GetExp());
    }

    private static void AddItem(ItemData __instance, ref int __0)
    {
        if (Live is not { } g || !g.items.Enabled || AppData.GetInstance() is not { } app ||
            !g.Owns(__instance, app) || !OrdinaryItem(__instance)) return;
        __0 = GainInt(__0, g.items, __instance.have_, ItemMaximum(__instance));
    }

    private static void SubItem(ItemData __instance, ref int __0)
    {
        if (__0 > 0 && Live is { } g && AppData.GetInstance() is { } app &&
            g.Owns(__instance, app) && OrdinaryItem(__instance) && g.keepItems.Enabled) __0 = 0;
    }

    private static void EquipLevel(Equip __instance, ref int __0)
    {
        if (__0 <= 0 || Live is not { } g || !g.heroLevel.Enabled ||
            AppData.GetInstance() is not { } app || !g.Owns(__instance, app)) return;
        int max = __instance.GetLevelMax();
        __0 = GainInt(__0, g.heroLevel, __instance.level_, max);
    }

    private static void AddKaizou(EquipData __instance, ref int __0)
    {
        if (Live is not { } g || !g.kaizou.Enabled || AppData.GetInstance() is not { } app ||
            !g.Owns(__instance, app)) return;
        __0 = GainInt(__0, g.kaizou, __instance.kaizouPoint_, CounterLimit);
    }

    private static void SubKaizou(EquipData __instance, ref int __0)
    {
        if (__0 > 0 && Live is { } g && AppData.GetInstance() is { } app &&
            g.Owns(__instance, app) && g.keepKaizou.Enabled) __0 = 0;
    }

    private static void AddBond(EquipData __instance, ref int __0)
    {
        if (Live is not { } g || !g.bond.Enabled || AppData.GetInstance() is not { } app ||
            !g.Owns(__instance, app)) return;
        __0 = GainInt(__0, g.bond, __instance.yuujyouPoint_, EquipData.YUUJYOU_POINT_MAX);
    }

    private static void AddStars(EquipData __instance, ref int __0)
    {
        if (Live is not { } g || !g.stars.Enabled || AppData.GetInstance() is not { } app ||
            !g.Owns(__instance, app)) return;
        __0 = GainInt(__0, g.stars, __instance.star_, EquipData.MAX_STAR);
    }

    private static void SubStars(EquipData __instance, ref int __0)
    {
        if (__0 > 0 && Live is { } g && AppData.GetInstance() is { } app &&
            g.Owns(__instance, app) && g.keepStars.Enabled) __0 = 0;
    }

    private static void HeroWalk(Human __instance, ref float __result)
    {
        if (__result <= 0 || Live is not { } g || !g.heroSpeed.Enabled ||
            AppData.GetInstance() is not { } app || !g.Owns(__instance, app)) return;
        __result *= g.heroSpeed.Value;
    }

    private static void BattleWalk(StageHuman __instance, ref float __result)
    {
        if (__result <= 0 || Live is not { } g || !g.battleSpeed.Enabled ||
            AppData.GetInstance() is not { } app || !g.IsBattleMember(__instance, app) ||
            __instance.type_ != StageHuman.TYPE_RESIDENT) return;
        __result *= g.battleSpeed.Value;
    }

    private static void Damage(StageHuman __instance, StageHuman? __0, ref int __1)
    {
        if (__1 <= 0 || Live is not { } g || AppData.GetInstance() is not { } app ||
            !g.IsBattleMember(__instance, app)) return;
        if (__instance.type_ == StageHuman.TYPE_RESIDENT && g.battleHp.Enabled)
        {
            __1 = 0;
            return;
        }
        if (__instance.type_ == StageHuman.TYPE_ENEMY && __0 != null &&
            __0.type_ == StageHuman.TYPE_RESIDENT && g.IsBattleMember(__0, app))
            __1 = GainInt(__1, g.battleDamage);
    }

    private static void AddHenshin(StageHuman __instance, ref int __0)
    {
        if (Live is not { } g || !g.henshin.Enabled || AppData.GetInstance() is not { } app ||
            !g.IsBattleMember(__instance, app) || __instance.type_ != StageHuman.TYPE_RESIDENT) return;
        __0 = GainInt(__0, g.henshin, __instance.GetHenshinPoint(), __instance.GetHenshinPointMax());
    }

    private bool IsBattleMember(StageHuman? human, AppData app)
    {
        if (!Owns(app) || human == null || app.stageMap_ == null || app.battleHumans_ is not { } members) return false;
        for (int i = 0; i < members.Size(); i++)
            if (members.Get(i)?.Pointer == human.Pointer) return true;
        return false;
    }
}
