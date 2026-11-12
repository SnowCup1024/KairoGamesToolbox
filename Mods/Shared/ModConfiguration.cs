using System.Text.Json;

namespace KairoMods.Protocol;

public static class ModConfiguration
{
    private sealed record Document(int Schema, uint AppId, Dictionary<string, FeatureState> Features);
    public static string FilePath(string directory, uint appId)
        => Path.Combine(Path.GetFullPath(directory), "BepInEx", "config", $"KairoMods.{appId}.json");

    private static void CheckPath(string path)
    {
        for (string? current = path; current != null; current = Path.GetDirectoryName(current))
            if ((File.Exists(current) || Directory.Exists(current))
                && (File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Configuration path contains a link.");
    }

    public static Dictionary<string, FeatureState> Defaults(IReadOnlyDictionary<string, FeatureRule> rules)
        => rules.Where(p => p.Value.Kind != FeatureKind.Action).ToDictionary(p => p.Key, p => p.Value.DefaultState);

    public static Dictionary<string, FeatureState> Load(string directory, uint appId,
        IReadOnlyDictionary<string, FeatureRule> rules, out string? warning)
    {
        var result = Defaults(rules);
        warning = null;
        var path = FilePath(directory, appId);
        try
        {
            CheckPath(path);
            if (!File.Exists(path)) return result;
            using var stream = File.OpenRead(path);
            if (stream.Length > ControlProtocol.MaxMessageBytes) throw new InvalidDataException("Configuration too large.");
            using var json = JsonDocument.Parse(stream);
            var root = json.RootElement;
            int schema = root.GetProperty("Schema").GetInt32();
            if (schema is not (1 or 2) || root.GetProperty("AppId").GetUInt32() != appId)
                throw new InvalidDataException("Configuration identity or schema mismatch.");
            var stored = root.GetProperty("Features");
            foreach (var (id, rule) in rules.Where(p => p.Value.Kind != FeatureKind.Action && p.Value.Persist))
            {
                var found = stored.TryGetProperty(id, out var value);
                if (!found)
                    foreach (var previous in rule.PreviousIds ?? Array.Empty<string>())
                        if (stored.TryGetProperty(previous, out value)) { found = true; break; }
                if (!found) continue;
                var state = new FeatureState(value.GetProperty("Enabled").GetBoolean(),
                    value.GetProperty(schema == 1 ? "Multiplier" : "Value").GetDecimal());
                if (rule.Accepts(state)) result[id] = state;
                else warning = "Some settings no longer match the definition and were reset.";
            }
            return result;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException
            or InvalidOperationException or KeyNotFoundException or FormatException or OverflowException)
        {
            warning = ex.Message;
            return Defaults(rules);
        }
    }

    public static void Save(string directory, uint appId, IReadOnlyDictionary<string, FeatureRule> rules,
        Dictionary<string, FeatureState> features)
    {
        ControlProtocol.ValidateState(rules, features);
        var saved = features.Where(p => rules[p.Key].Persist).ToDictionary(p => p.Key, p => p.Value);
        var bytes = JsonSerializer.SerializeToUtf8Bytes(new Document(2, appId, saved));
        if (bytes.Length > ControlProtocol.MaxMessageBytes) throw new InvalidDataException("Configuration too large.");
        var path = FilePath(directory, appId);
        CheckPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllBytes(temporary, bytes);
            CheckPath(path);
            File.Move(temporary, path, true);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
}
