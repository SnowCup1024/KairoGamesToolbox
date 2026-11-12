using System.Text.Json.Serialization;

namespace KairoMods.Protocol;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum FeatureKind { Toggle, Number, Choice, Action }

public sealed record FeatureState(bool Enabled = false, decimal Value = 0);

public sealed record FeatureRule(FeatureKind Kind = FeatureKind.Toggle, decimal DefaultValue = 0,
    decimal Minimum = 0, decimal Maximum = 0, decimal Step = 1,
    decimal[]? Choices = null, bool Persist = true, string[]? PreviousIds = null)
{
    public FeatureState DefaultState => new(false, DefaultValue);
    public bool Accepts(FeatureState state) => Kind switch
    {
        FeatureKind.Toggle => state.Value == DefaultValue,
        FeatureKind.Action => false,
        FeatureKind.Choice => Choices?.Contains(state.Value) == true,
        FeatureKind.Number => state.Value >= Minimum && state.Value <= Maximum && Step > 0
            && Remainder(state.Value, Step) == Remainder(Minimum, Step),
        _ => false
    };

    private static decimal Remainder(decimal value, decimal step)
    {
        var remainder = value % step;
        return remainder < 0 ? remainder + step : remainder;
    }

    public void Validate()
    {
        if (!Enum.IsDefined(typeof(FeatureKind), Kind) || Step <= 0 || Minimum > Maximum
            || (Kind == FeatureKind.Action && Persist)
            || (Kind == FeatureKind.Choice && (Choices == null || Choices.Length == 0 || Choices.Distinct().Count() != Choices.Length))
            || (Kind != FeatureKind.Action && !Accepts(DefaultState)))
            throw new InvalidDataException("Invalid feature rule.");
    }
}

public sealed record ModControlRequest(int Protocol, string Action,
    Dictionary<string, FeatureState>? Features = null, string? FeatureId = null,
    string? Session = null, string? RequestId = null);
public sealed record ModControlResponse(int Protocol, uint AppId, string Directory, string Session,
    bool Ready, Dictionary<string, FeatureState> Features, string? Error = null, string? RequestId = null);

public static class ControlProtocol
{
    public const int Version = 3;
    public const int MaxMessageBytes = 65536;

    public static void ValidateState(IReadOnlyDictionary<string, FeatureRule> rules,
        IReadOnlyDictionary<string, FeatureState> states)
    {
        var settings = rules.Where(p => p.Value.Kind != FeatureKind.Action).ToDictionary(p => p.Key, p => p.Value);
        if (!settings.Keys.ToHashSet().SetEquals(states.Keys)
            || states.Any(p => p.Value == null || !settings[p.Key].Accepts(p.Value)))
            throw new InvalidDataException("Feature state does not match its definition.");
    }
}
