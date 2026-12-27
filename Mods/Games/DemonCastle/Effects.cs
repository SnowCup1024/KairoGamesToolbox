using data;
using game;
using main;

namespace KairoMods;

internal sealed partial class Gameplay
{
    private Resource? PointResource(int type) =>
        type == UserData.RESEARCHP_MONSTER_POINT ? monsterPoint :
        type == UserData.RESEARCHP_DIAMOND ? diamond : null;

    private Resource? ResourceFor(Option option) => resources.FirstOrDefault(r => r.Set == option);

    public override long Current(Option option)
    {
        if (!Ready || owner == null || user == null) return 0;
        return ResourceFor(option) is { } resource ? Read(resource) : 0;
    }

    private long Read(Resource resource)
    {
        if (resource == cash) return owner!.save_.lngs[AppData.SAVEL_MONEY];
        if (resource == monsterPoint) return user!.Get_researchPoint(UserData.RESEARCHP_MONSTER_POINT);
        if (resource == diamond) return user!.Get_researchPoint(UserData.RESEARCHP_DIAMOND);
        return user!.Get_medalNum();
    }

    public override long Maximum(Option option) => Ready ? ResourceFor(option)?.Maximum ?? 0 : 0;
    public override string Preview(Option action) => "";
    public override string Execute(Option action, long? amount)
    {
        if (!Cheats || !Ready || owner == null || user == null || gameForm == null ||
            !ReferenceEquals(gameForm, owner.frmGame_) || slot != AppData.currentSaveSlot_ || BaseScreen() != "GameForm")
            return "游戏会话已变化";
        if (ResourceFor(action) is not { } resource || amount is not long value ||
            value < 0 || value > resource.Maximum) return "超出可用范围";

        // Absolute balance edits use the game's backing field or setter and do not count as earned income.
        if (resource == cash) owner.save_.lngs[AppData.SAVEL_MONEY] = value;
        else if (resource == monsterPoint) user.Set_researchPoint(UserData.RESEARCHP_MONSTER_POINT, (int)value);
        else if (resource == diamond) user.Set_researchPoint(UserData.RESEARCHP_DIAMOND, (int)value);
        else user.Set_medalNum((int)value);
        gameForm.Set_allDraw(2);
        return $"当前{action.Label.Substring(2)}   {Read(resource):N0}";
    }

    // All native add methods use Int32 bookkeeping even if the balance itself is Int64.
    // Amplify only positive gains and leave already higher values untouched.
    private static long Gain(long amount, long before, long maximum, Option gain)
    {
        if (amount <= 0 || !gain.Enabled || before >= maximum) return amount;
        long capacity = maximum - Math.Max(0, before);
        long capped = amount > capacity / gain.Value ? capacity : amount * gain.Value;
        return Math.Max(amount, capped);
    }

    private static int Gain(int amount, Option gain, int maximum = 1_000_000)
    {
        if (amount <= 0 || !gain.Enabled) return amount;
        return (int)Math.Max(amount, Math.Min((long)maximum, (long)amount * gain.Value));
    }

    private static int StockChange(int delta, int before, Option keep, Option gain, int max = 9999)
    {
        if (delta < 0 && keep.Enabled) return 0;
        return (int)Gain((long)delta, before, max, gain);
    }

    private static void AddMoney(AppData __instance, ref long __0)
    {
        if (Live is not { } g || !ReferenceEquals(__instance, g.owner)) return;
        if (__0 < 0 && g.cash.Keep.Enabled) __0 = 0;
        else __0 = Gain(__0, g.Read(g.cash), g.cash.Maximum, g.cash.Gain);
    }

    private static void SubMoney(AppData __instance, ref int __0)
    {
        if (Live is { } g && ReferenceEquals(__instance, g.owner) && __0 > 0 && g.cash.Keep.Enabled)
            __0 = 0;
    }

    private static void AddPoints(UserData __instance, int __0, ref int __1)
    {
        if (Live is not { } g || !ReferenceEquals(__instance, g.user) || g.PointResource(__0) is not { } resource)
            return;
        __1 = StockChange(__1, __instance.Get_researchPoint(__0), resource.Keep, resource.Gain);
    }

    private static void SubPoints(UserData __instance, int __0, ref int __1)
    {
        if (Live is { } g && ReferenceEquals(__instance, g.user) && __1 > 0 && g.PointResource(__0)?.Keep.Enabled == true)
            __1 = 0;
    }

    private static void ItemCount(ItemData __instance, ref int __0)
    {
        if (Live is not { } g) return;
        if (ReferenceEquals(__instance, ItemData.data_medal))
            __0 = StockChange(__0, __instance.Get_haveNum(), g.medals.Keep, g.medals.Gain);
        else
            __0 = StockChange(__0, __instance.Get_haveNum(), g.keepItems, g.items);
    }

    private static void EquipmentCount(object __instance, ref int __0)
    {
        if (Live is not { } g) return;
        int before = __instance switch
        {
            WeaponData weapon => weapon.Get_haveNum(),
            ArmourData armour => armour.Get_haveNum(),
            AccessoryData accessory => accessory.Get_haveNum(),
            _ => 0
        };
        __0 = StockChange(__0, before, g.keepEquipment, g.equipment);
    }

    private static void FacilityCount(TenantData __instance, ref int __0)
    {
        if (Live is { } g)
            __0 = StockChange(__0, __instance.Get_haveNum(), g.keepFacilities, g.facilities);
    }

    private static bool OwnMonster(MonsterObjData monster) => !monster.Is_enemyCharaTeam() &&
        ReferenceEquals(monster, monster.Get_monsterObjData_fromId(monster.Get_id()));

    private static void MonsterExperience(MonsterObjData __instance, ref int __0)
    {
        if (Live is { } g && g.monsterExp.Enabled && OwnMonster(__instance))
            __0 = Gain(__0, g.monsterExp, 100_000);
    }

    private static void HumanExperience(CharacterObjData __instance, ref int __0)
    {
        if (Live is { } g && g.humanExp.Enabled && __instance.Is_userDemonTeam())
            __0 = Gain(__0, g.humanExp, 100_000);
    }

    private static void Walk(Character2 __instance, ref float __result)
    {
        if (Live is { } g && g.walk.Enabled && __instance.Is_userDemonTeam())
            __result *= g.walk.Value;
    }

    private static void MonsterMental(MonsterObjData __instance, ref int __1)
    {
        if (Live is { } g && (g.mental.Enabled || g.keepMental.Enabled) && OwnMonster(__instance))
            __1 = __1 < 0 && g.keepMental.Enabled ? 0 : Gain(__1, g.mental, 1_000);
    }

    private static void HumanMental(CharacterObjData __instance, ref int __1)
    {
        if (Live is { } g && __instance.Is_userDemonTeam())
            __1 = __1 < 0 && g.keepMental.Enabled ? 0 : Gain(__1, g.mental, 1_000);
    }

    private static bool Damage(Character2? __0, Character2? __1, ref int __2, ref bool __result)
    {
        if (Live is not { } g || __1 == null || __2 <= 0) return true;
        if (g.health.Enabled && __1.Is_userDemonTeam())
        {
            __result = false;
            return false;
        }
        if (g.damage.Enabled && __0?.Is_userDemonTeam() == true && __1.Is_enemyCharaTeam())
            __2 = Gain(__2, g.damage);
        return true;
    }

    private static void PowerBar(Character2 __instance, ref int __0)
    {
        if (__0 < 0 && Live?.health.Enabled == true && __instance.Is_userDemonTeam()) __0 = 0;
    }

    private static void Heal(ref int __0, Character2 __1)
    {
        if (Live is { } g && g.heal.Enabled && __1.Is_userDemonTeam())
            __0 = Gain(__0, g.heal);
    }

    private static void StatusGuard(Character2 __instance, ref bool __result)
    {
        if (Live?.status.Enabled == true && __instance.Is_userDemonTeam()) __result = true;
    }

    private static void Charge(Character2 __instance, ref int __0)
    {
        if (__0 > 0 && Live is { } g && g.charge.Enabled && __instance.Is_userDemonTeam())
            __0 = Math.Max(1, __0 / g.charge.Value);
    }

    private static void TrapDamage(ref int __result)
    {
        if (Live is { } g) __result = Gain(__result, g.trapDamage);
    }

    private static void Waive(ref int cost, Option? option)
    {
        if (cost > 0 && option?.Enabled == true) cost = 0;
    }

    private static void FreeBuild(ref int __result) => Waive(ref __result, Live?.freeBuild);
    private static void FreeQuest(ref int __result) => Waive(ref __result, Live?.freeQuest);
    private static void FreeTrap(ref int __result) => Waive(ref __result, Live?.freeTrap);

    private static void FastBuild(Tenant __instance)
    {
        if (Live?.build.Enabled == true && __instance.stateCnt_ < __instance.buildTime_)
            __instance.stateCnt_ = __instance.buildTime_;
    }

    private static void Popularity(UserData __instance, ref int __0)
    {
        if (Live is { } g && ReferenceEquals(__instance, g.user))
            __0 = __0 < 0 && g.keepPopularity.Enabled ? 0 : Gain(__0, g.popularity, 9999);
    }

    private static void Reputation(UserData __instance, ref int __0)
    {
        if (Live is { } g && ReferenceEquals(__instance, g.user))
            __0 = Gain(__0, g.reputation, 300);
    }

    private static void Danger(UserData __instance, ref int __0)
    {
        if (__0 > 0 && Live is { } g && g.keepDanger.Enabled && ReferenceEquals(__instance, g.user))
            __0 = 0;
    }

    private static void FrameRate(ref int __result)
    {
        if (__result is > 2 and <= 120 && Live is { Cheats: true } g && g.gear.Enabled)
            __result *= g.gear.Value;
    }
}
