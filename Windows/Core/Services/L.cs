using System.Text.Json;

namespace KairosoftGameToolbox.Services;

public static class L
{
    public static readonly string[] Languages = { "zh-CN", "zh-TW", "en", "ja" };
    public static string Language => Languages.Contains(SettingsService.Instance.Current.Language) ? SettingsService.Instance.Current.Language : "zh-CN";
    private static readonly Lazy<Dictionary<string, Dictionary<string, string>>> translations = new(Load);
    private static Dictionary<string, Dictionary<string, string>> Load()
    {
        using var source = typeof(L).Assembly.GetManifestResourceStream("Localization.json");
        return source == null ? new() : JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, string>>>(source)!;
    }
    public static string T(string source)
    {
        var language = Language;
        return language == "zh-CN" ? source
            : translations.Value.TryGetValue(source, out var texts) ? texts.GetValueOrDefault(language) ?? source : source;
    }

    public static string F(string source, params object?[] args) => string.Format(T(source), args);

    public static string GameName(uint appId, string fallback)
    {
        var entry = AppIdCatalog.Bundled.Find(appId);
        if (entry == null) return fallback;

        var name = Language switch
        {
            "zh-TW" => entry.TraditionalChineseName,
            "en" => entry.Name,
            "ja" => entry.JapaneseName,
            _ => entry.ChineseName,
        };
        return string.IsNullOrWhiteSpace(name) ? fallback : name;
    }

    public static IEnumerable<string> GameSearchNames(uint appId)
    {
        var entry = AppIdCatalog.Bundled.Find(appId);
        if (entry == null) yield break;
        yield return entry.ChineseName;
        yield return entry.TraditionalChineseName;
        yield return entry.Name;
        yield return entry.JapaneseName;
    }
}
