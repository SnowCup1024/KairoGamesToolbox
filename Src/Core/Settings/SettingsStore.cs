using System.Text.Json;

namespace KairosoftGameToolbox.Core.Settings;

public record WindowBounds(int X, int Y, int Width, int Height);
public record Preferences(string Theme = "Default", bool RememberWindow = true, WindowBounds? Bounds = null,
    string Backdrop = "Recommended");

public sealed class SettingsStore
{
    private static readonly JsonSerializerOptions Format = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true
    };

    private readonly string path = AppPaths.Settings;

    public Preferences Load()
    {
        try
        {
            var saved = JsonSerializer.Deserialize<Preferences>(File.ReadAllText(path), Format) ?? new();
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

    public bool Save(Preferences value)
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
            BetaLog.Write("保存外观设置失败", ex);
            return false;
        }
    }
}
