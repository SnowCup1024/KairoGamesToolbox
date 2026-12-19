using System.Text.Json;

namespace KairosoftGameToolbox.Core.Settings;

public record WindowBounds(int X, int Y, int Width, int Height);
public record Preferences(string Theme = "Default", bool RememberWindow = true, WindowBounds? Bounds = null,
    string Backdrop = "Recommended", bool MinimizeOnPlay = true, bool MinimizeToTray = true, bool CloseToMinimize = false);

public sealed class SettingsStore
{
    private static readonly JsonSerializerOptions Format = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true
    };

    private sealed record LibraryPreferences(int Sort = -1, Dictionary<uint, string>? Sources = null);
    private LibraryPreferences Library { get => field ??= ReadLibrary(); set; }
    private static string LibraryPath => Path.Combine(AppPaths.Root, "Settings", "library.json");

    private static LibraryPreferences ReadLibrary()
    {
        try
        {
            var saved = JsonSerializer.Deserialize<LibraryPreferences>(File.ReadAllText(LibraryPath), Format);
            return saved ?? new();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            if (ex is not FileNotFoundException) BetaLog.Write("读取游戏库偏好失败", ex);
            return new();
        }
    }

    public Preferences Load()
    {
        try
        {
            var saved = JsonSerializer.Deserialize<Preferences>(File.ReadAllText(AppPaths.Settings), Format) ?? new();
            return saved with
            {
                Theme = saved.Theme is "Dark" or "Light" ? saved.Theme : "Default",
                Backdrop = saved.Backdrop is "Solid" or "Mica" or "Acrylic" ? saved.Backdrop : "Recommended",
                Bounds = saved.RememberWindow && saved.Bounds is { Width: > 0, Height: > 0 } ? saved.Bounds : null
            };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            if (ex is not FileNotFoundException) BetaLog.Write("读取外观设置失败", ex);
            return new();
        }
    }

    public bool Save(Preferences value) => Write(AppPaths.Settings, value);
    public int LoadSort() => Library.Sort is >= -1 and <= 5 ? Library.Sort : -1;
    public bool SaveSort(int sort) => SaveLibrary(Library with { Sort = sort });
    public string? Source(uint id) => Library.Sources?.GetValueOrDefault(id);
    public bool SaveSource(uint id, string source)
    {
        var sources = Library.Sources ?? new();
        sources[id] = source;
        return SaveLibrary(Library with { Sources = sources });
    }

    private bool SaveLibrary(LibraryPreferences value)
    {
        Library = value;
        return Write(LibraryPath, value);
    }

    private static bool Write<T>(string path, T value)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var temp = path + "." + Environment.ProcessId + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(value, Format) + Environment.NewLine);
            File.Move(temp, path, true);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            BetaLog.Write("保存设置失败", ex);
            return false;
        }
    }
}
