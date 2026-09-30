using KairoMods.Protocol;

namespace KairoMods.SkyshipQuestStory;

internal sealed class ControlState
{
    public static readonly string[] FeatureIds = { "moneyReverse", "pointReverse", "buildingReverse", "itemReverse" };
    private Dictionary<string, FeatureState> states = FeatureIds.ToDictionary(id => id, _ => new FeatureState());
    public Dictionary<string, FeatureState> Snapshot() => new(states);
    public FeatureState Get(string id) => states[id];
    public string? Configure(Dictionary<string, FeatureState>? desired)
    {
        if (desired == null || desired.Count != FeatureIds.Length || desired.Any(p => !states.ContainsKey(p.Key)
            || p.Value == null || !ControlProtocol.ValidMultiplier(p.Value.Multiplier))) return "Invalid feature settings";
        states = new(desired);
        return null;
    }
    // Native type names, not observed item IDs: includes unobserved items of these classes.
    public static string? InventoryFeature(string type) => type switch
    {
        "data.ItemData" => "itemReverse", "data.EquipData" => "itemReverse", "data.AbilityData" => "itemReverse",
        "data.ShipInChipModel" => "buildingReverse", "data.WharfChipModel" => "buildingReverse",
        "data.SkyVehicleData" => "itemReverse", "data.SkyVehicleEquipData" => "itemReverse",
        "data.SugorokuItem" => "itemReverse", _ => null
    };
    public static long Refund(long before, long after, long requested, FeatureState setting, long maximum)
    {
        if (!setting.Enabled || !ControlProtocol.ValidMultiplier(setting.Multiplier) || requested >= 0
            || before < 0 || after < 0 || maximum <= 0 || before > maximum || after > maximum) return 0;
        decimal spent = (decimal)before - after;
        if (spent <= 0) return 0;
        decimal target = Math.Min((decimal)maximum, before + spent * setting.Multiplier);
        return (long)(target - after);
    }
}

// Main-thread transaction guard. The outermost call owns settlement, including when it throws.
internal sealed class ConsumptionGuard
{
    private readonly HashSet<string> active = new();
    public int Loading { get; private set; }
    public bool Refunding { get; set; }
    public void BeginLoad() => Loading++;
    public void EndLoad() => Loading = Math.Max(0, Loading - 1);
    public bool Enter(string key)
    {
        if (Loading > 0 || Refunding || !active.Add(key)) return false;
        return true;
    }
    public void Exit(string key) => active.Remove(key);
}
