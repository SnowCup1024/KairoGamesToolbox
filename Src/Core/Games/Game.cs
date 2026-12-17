using System.Text;
using TinyPinyin;
using System.Text.Json.Serialization;

namespace KairosoftGameToolbox.Core.Games;

public sealed record ReleaseInfo(bool ComingSoon, long? Timestamp, string? Message);
public sealed record Game(uint Appid, Dictionary<string, string> Names, ReleaseInfo Release,
    string? CoverUrl, [property: JsonPropertyName("description_zh_cn")] string? Description)
{
    [JsonPropertyName("steam_names")]
    public Dictionary<string, string>? SteamNames { get; init; }

    private string[]? syllables;
    private string[] Syllables => syllables ??= PinyinHelper.GetPinyin(Title, " ")
        .Split(' ', StringSplitOptions.RemoveEmptyEntries);
    public string Title => Names["schinese"];
    public string English => Names["english"];
    public string SortName => Normalize(string.Concat(Syllables));
    public string Initials => Normalize(string.Concat(Syllables.Select(s => s[0])));
    public string DateLabel => Release.Timestamp is long seconds
        ? (Release.ComingSoon ? "预计发行时间 " : "发行时间 ") + DateTimeOffset.FromUnixTimeSeconds(seconds).ToLocalTime().ToString("yyyy-MM-dd")
        : Release.Message ?? "发行时间待定";

    public static string Normalize(string value) => new(value.Normalize(NormalizationForm.FormKC)
        .Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());

    public bool Matches(string query) => query.Length == 0 || Appid.ToString() == query
        || Names.Values.Any(name => Normalize(name).Contains(query))
        || SteamNames?.Values.Any(name => !string.IsNullOrWhiteSpace(name) && Normalize(name).Contains(query)) == true
        || SortName.Contains(query) || Initials.Contains(query);
}
