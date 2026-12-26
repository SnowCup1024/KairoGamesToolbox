using data;
using game;
using game.battle;
using game.human;
using HarmonyLib;
using main;
using Point = game.Player.Point;
using GameForm = form.GameForm;

namespace KairoMods;

internal sealed partial class Gameplay
{
    [ThreadStatic] private static bool setting, adding;
    [ThreadStatic] private static int constructing;
    private Resource? ResourceFor(int type) =>
        type == Point.TYPE_MONEY ? cash : type == Point.TYPE_FOOD ? food :
        type == Point.TYPE_OIL ? oil : type == Point.TYPE_MEDAL ? medals : null;
    private int TypeOf(Option option) =>
        option == cash.Set ? Point.TYPE_MONEY : option == food.Set ? Point.TYPE_FOOD :
        option == oil.Set ? Point.TYPE_OIL : option == medals.Set ? Point.TYPE_MEDAL : -1;

    // Money is signed Int64, unlike the three capacity-limited stock counters.
    private static long Cap(Player player,int type) =>
        type == Point.TYPE_MONEY ? 999_999_999_999L : type == Point.TYPE_FOOD ? player.FoodMax :
        type == Point.TYPE_OIL ? player.OilMax : type == Point.TYPE_MEDAL ? player.MedalMax : 0;
    public override long Current(Option option) => Ready && PlayerNow is { } p ? p.point_.Get(TypeOf(option)) : 0;
    public override long Maximum(Option option) => Ready && PlayerNow is { } p ? Math.Max(0,Cap(p,TypeOf(option))) : 0;
    public override string Preview(Option action) => "";
    public override string Execute(Option action,long? amount)
    {
        if (!Cheats || !Ready || PlayerNow is not { } p || p.Pointer != owner ||
            slot != AppData.currentSaveSlot_ || BaseScreen() != "GameForm") return "游戏会话已变化";
        int type = TypeOf(action);
        if (type < 0 || amount is not long value || value < 0 || value > Cap(p,type)) return "超出可用范围";
        setting = true;
        try { p.point_.SetValue(type,value); }
        finally { setting = false; }
        return $"当前{action.Label[2..]}   {p.point_.Get(type):N0}";
    }

    private static void Change(Point __instance,int __0,ref long __1)
    {
        if (setting || Live is not { } g || g.ResourceFor(__0) is not { } r ||
            __instance.player_ is not { } player || player.Pointer != g.owner) return;
        bool keep = r.Keep.Enabled || (constructing > 0 && r == g.cash && g.free.Enabled);
        if (!keep && !r.Gain.Enabled) return;
        long now = __instance.Get(__0);
        if (__1 < now && keep) __1 = now;
        if (__1 <= now || now < 0 || !r.Gain.Enabled) return;
        long max = Cap(player,__0);
        if (max <= __1) return;
        long delta = __1-now;
        __1 = delta > (max-now)/r.Gain.Value ? max : now + delta*r.Gain.Value;
    }

    // Add real warehouse entries, retaining the material ID and grade.
    private static void Material(Player __instance,int __0,int __1,bool __result)
    {
        if (!__result || adding || Live is not { } g || __instance.Pointer != g.owner || !g.material.Enabled) return;
        adding = true;
        try
        {
            for (int i = 1; i < g.material.Value; i++)
                if (!__instance.AddMaterial(__0,__1)) break;
        }
        finally { adding = false; }
    }

    private void Construction()
    {
        // Costs are inlined into placement callbacks. Scope the waiver to these debits.
        try
        {
            foreach (var (type,name) in new[]{
                (typeof(GameForm),"ProShipInBuildRoad"),
                (typeof(GameForm.__c__DisplayClass266_0),"_ProShipInBuild_b__0"),
                (typeof(GameForm.__c__DisplayClass298_0),"_BuildWharfBuild_b__0") })
                hooks.Patch(AccessTools.Method(type,name),
                    prefix:new HarmonyMethod(typeof(Gameplay),nameof(EnterBuild)),
                    finalizer:new HarmonyMethod(typeof(Gameplay),nameof(ExitBuild)));
        }
        catch (Exception e) { free.Available = false; warn(e.ToString()); }
    }
    private static void EnterBuild() => constructing++;
    private static void ExitBuild() => constructing = Math.Max(0,constructing-1);

    private static int Gain(int value,Option? option) => value > 0 && option?.Enabled == true
        ? (int)Math.Max(value, Math.Min(int.MaxValue/2L, (long)value*option.Value)) : value;

    private static void Rank(Player __instance,ref int __0)
    {
        if (Live is { } g && __instance.Pointer == g.owner) __0 = Gain(__0,g.rank);
    }
    private static void Know(Player.State.Know __instance,ref int __1)
    {
        if (Live is { } g && g.knowledge.Enabled && PlayerNow?.state_?.know_?.Pointer == __instance.Pointer)
            __1 = Gain(__1,g.knowledge);
    }

    // The same experience routine is used for units, vehicles, buildings and cities.
    // Only modify objects owned by the currently loaded game.
    private Option? ExperienceSource(IntPtr id)
    {
        var app = AppData.GetInstance();
        if (crew.Enabled || monster.Enabled)
        {
            var humans = app.humans_;
            for (int i = 0; humans != null && i < humans.Count; i++)
            {
                var c = humans[i]?.crew_;
                if (c?.lvo_?.Pointer == id && c.IsPlayer)
                    return c.TryCast<Monster>() != null ? monster : crew;
            }
        }
        if (air.Enabled)
        {
            var vehicles = app.skyVehicles_;
            for (int i = 0; vehicles != null && i < vehicles.Count; i++)
                if (vehicles[i]?.lvo_?.Pointer == id) return air;
        }
        if (facility.Enabled)
        {
            var ships = Xls.ShipInChipModelList;
            for (int i = 0; ships != null && i < ships.Length; i++)
                if (ships[i]?.lvo_?.Pointer == id) return facility;
            var wharfs = Xls.WharfChipModelList;
            for (int i = 0; wharfs != null && i < wharfs.Length; i++)
                if (wharfs[i]?.lvo_?.Pointer == id) return facility;
        }
        return null;
    }
    private static void Experience(ext.game.LvupObject __instance,ref long __0)
    {
        if (__0 > 0 && Live is { } g && g.ExperienceSource(__instance.Pointer) is { Enabled:true } option &&
            __0 <= long.MaxValue/option.Value) __0 *= option.Value;
    }

    private static void Walk(Human __instance,ref float __result)
    {
        if (Live is { } g && g.walk.Enabled && __instance.crew_?.IsPlayer == true) __result *= g.walk.Value;
    }
    private static void Heal(Human __instance,ref int __result)
    {
        if (Live is { } g && g.heal.Enabled && __instance.crew_?.IsPlayer == true) __result = Gain(__result,g.heal);
    }
    private static void Analyze(Crew __instance,ref int __result)
    {
        if (Live is { } g && g.analysis.Enabled && __instance.IsPlayer) __result = Gain(__result,g.analysis);
    }

    private static bool LocalBattle(FighterBase f)
    {
        var search = f.TryCast<SearchFighter>();
        if (search != null) return search.field_?.IsNetBattle == false;
        return f.TryCast<DeckFighter>() != null && PlayerNow?.bossBattle_?.IsNetBattle != true;
    }
    private static void Health(FighterBase __instance,ref int __0)
    {
        if (Live is not { } g || (!g.hp.Enabled && !g.damage.Enabled) || !LocalBattle(__instance)) return;
        int old = __instance.BattleHP;
        if (old <= 0 || __0 >= old) return;
        if (__instance.IsPlayerGroup && g.hp.Enabled) __0 = old;
        else if (__instance.IsEnemyGroup && g.damage.Enabled)
            __0 = (int)Math.Max(0,old-((long)old-__0)*g.damage.Value);
    }
    private static void Spirit(Crew __instance,ref float __0)
    {
        if (Live?.sp.Enabled == true && __instance.IsPlayer && PlayerNow?.bossBattle_?.IsNetBattle != true)
            __0 = Math.Max(__instance.BattleSP,__0);
    }
    private static void Critical(FighterBase __instance,ref bool __result)
    {
        if (Live?.critical.Enabled == true && __instance.IsPlayerGroup && LocalBattle(__instance)) __result = true;
    }
    private static void March(FighterBase __instance,ref float __result)
    {
        if (Live is { } g && g.march.Enabled && __instance.IsPlayerGroup && LocalBattle(__instance)) __result *= g.march.Value;
    }
    private static void Explore(ref float __result)
    {
        if (Live is { } g && g.explore.Enabled) __result *= g.explore.Value;
    }
    private static void Sail(game.vehicle.VehicleBase __instance,ref float __result)
    {
        if (Live is { } g && g.sailing.Enabled && __instance.IsPlayer) __result *= g.sailing.Value;
    }
    private static void Attack(FighterBase __instance,ref int __result)
    {
        if (Live is { } g && g.attack.Enabled && __instance.IsPlayerGroup && LocalBattle(__instance))
            __result = Gain(__result,g.attack);
    }
    private static void Work(Crew __instance,ref int __0)
    {
        if (__0 > 0 && Live?.power.Enabled == true && __instance.IsPlayer) __0 = 0;
    }
    private static void Inventory(BaseDataExt __instance,ref int __0)
    {
        if (Live is not { } g || (!g.items.Enabled && !g.keepItems.Enabled) ||
            __instance.TryCast<ItemData>() is not { } item) return;
        int old = item.Num;
        if (__0 < old && g.keepItems.Enabled) __0 = old;
        else if (__0 > old && old >= 0 && g.items.Enabled && item.MaxNum > __0)
            __0 = (int)Math.Min(item.MaxNum,old + (long)(__0-old)*g.items.Value);
    }
    private static void TreasureCost(ref int __result) => Waive(ref __result,Live?.treasureCost);
    private static void Discount(ref int __result)
    {
        if (Live?.discount.Enabled == true) __result = Math.Max(30,__result);
    }
    private static void Rest(ref int __result)
    {
        if (Live?.rest.Enabled == true) __result = Math.Max(90,__result);
    }
    private static void Enhance(ref int __result)
    {
        if (Live?.enhance.Enabled == true) __result = Math.Max(30,__result);
    }
    private static void Waive(ref int cost,Option? option)
    {
        if (cost > 0 && option?.Enabled == true) cost = 0;
    }
    private static void Quest(ref int __result) => Waive(ref __result,Live?.quest);
    private static void Voyage(ref int __result) => Waive(ref __result,Live?.voyage);
    private static void Patrol(ref int __result) => Waive(ref __result,Live?.patrol);
    private static void Training(ref int __result) => Waive(ref __result,Live?.training);
    private static void Smith(ref int __result) => Waive(ref __result,Live?.smith);
    private static void AirSmith(ref int __result) => Waive(ref __result,Live?.airSmith);
    private static void Build(ref int __result)
    {
        if (Live?.build.Enabled == true && __result > 1) __result = 1;
    }
    private static void Harvest(ref int __0) => __0 = Gain(__0,Live?.harvest);
    private static void Economy(ref int __0) => __0 = Gain(__0,Live?.economy);
    private static void Population(ref int __0) => __0 = Gain(__0,Live?.population);
    private static void Power(ref int __0) => __0 = Gain(__0,Live?.city);
    private static void Safety(ref int __0)
    {
        if (__0 < 0 && Live?.keepSafety.Enabled == true) __0 = 0;
        else __0 = Gain(__0,Live?.safety);
    }
}
