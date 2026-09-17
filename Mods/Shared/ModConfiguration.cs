using System.Text.Json;

namespace KairoMods.Protocol;

public static class ModConfiguration
{
    private sealed record Document(int Schema, uint AppId, Dictionary<string, FeatureState> Features);
    private const int MaximumBytes = 65536;

    public static string FilePath(string directory, uint appId)
        => Path.Combine(Path.GetFullPath(directory), "BepInEx", "config", $"KairoMods.{appId}.json");

    private static void CheckPath(string path)
    {
        for (string? current = path; current != null; current = Path.GetDirectoryName(current))
            if ((File.Exists(current) || Directory.Exists(current)) && (File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Configuration path contains a reparse point.");
    }

    public static Dictionary<string, FeatureState> Load(string directory, uint appId,
        IEnumerable<string> featureIds, out string? error)
    {
        var defaults = featureIds.ToDictionary(id => id, _ => new FeatureState());
        error = null;
        try
        {
            var path = FilePath(directory, appId);
            CheckPath(path);
            if (!File.Exists(path)) return defaults;
            using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            if (input.Length > MaximumBytes) throw new InvalidDataException("Configuration is too large.");
            var document = JsonSerializer.Deserialize<Document>(input);
            if (document == null || document.Schema != 1 || document.AppId != appId || document.Features == null
                || document.Features.Any(p => p.Value == null || !ControlProtocol.ValidMultiplier(p.Value.Multiplier)))
                throw new InvalidDataException("Invalid mod configuration.");
            // New features remain off; removed features are ignored.
            return defaults.ToDictionary(p => p.Key, p => document.Features.GetValueOrDefault(p.Key) ?? p.Value);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or JsonException)
        {
            error = ex.Message;
            return defaults;
        }
    }

    public static void Save(string directory, uint appId, IEnumerable<string> featureIds,
        Dictionary<string, FeatureState> features)
    {
        if (!features.Keys.ToHashSet().SetEquals(featureIds)
            || features.Values.Any(f => f == null || !ControlProtocol.ValidMultiplier(f.Multiplier)))
            throw new InvalidDataException("Invalid mod configuration.");
        var bytes = JsonSerializer.SerializeToUtf8Bytes(new Document(1, appId, new(features)));
        if (bytes.Length > MaximumBytes) throw new InvalidDataException("Configuration is too large.");
        var path = FilePath(directory, appId);
        CheckPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                output.Write(bytes);
                output.Flush(true);
            }
            CheckPath(path);
            File.Move(temporary, path, true);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
}
