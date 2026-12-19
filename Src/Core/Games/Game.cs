using System.Text;
using TinyPinyin;
using System.Text.Json.Serialization;

namespace KairosoftGameToolbox.Core.Games;

public sealed record ReleaseInfo(bool ComingSoon, long? Timestamp, string? Message);
public sealed record Game(uint Appid, Dictionary<string, string> Names, ReleaseInfo Release,
    string? CoverUrl, [property: JsonPropertyName("description_zh_cn")] string? Description)
{
    public string? HeroUrl { get; init; }
    public string? LogoUrl { get; init; }

    [JsonPropertyName("steam_names")]
    public Dictionary<string, string>? SteamNames { get; init; }

    private string[]? syllables;
    private string[] Syllables => syllables ??= PinyinHelper.GetPinyin(Title, " ")
        .Split(' ', StringSplitOptions.RemoveEmptyEntries)
        .Select(Normalize).Where(s => s.Length > 0).ToArray();
    public string Title => Names["schinese"];
    public string English => Names["english"];
    public string SortName => field ??= string.Concat(Syllables);
    public string Initials => field ??= string.Concat(Syllables.Select(s => s[0]));
    public string DateLabel => Release.Timestamp is long seconds
        ? (Release.ComingSoon ? "预计发行时间 " : "发行时间 ") + DateTimeOffset.FromUnixTimeSeconds(seconds).ToLocalTime().ToString("yyyy-MM-dd")
        : Release.Message ?? "发行时间待定";

    public static string Normalize(string value) => new(value.Normalize(NormalizationForm.FormKC)
        .Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());

    public bool Matches(string query) => query.Length == 0 || Appid.ToString() == query
        || Names.Values.Any(name => Normalize(name).Contains(query))
        || SteamNames?.Values.Any(name => !string.IsNullOrWhiteSpace(name) && Normalize(name).Contains(query)) == true
        || SortName.Contains(query) || Initials.Contains(query) || MatchesPinyin(query);

    public bool MatchesChineseSubsequence(string query)
    {
        if (query.Length < 2 || !query.Any(c => c is >= '\u3400' and <= '\u9fff')) return false;
        bool MatchesTitle(string title)
        {
            var index = 0;
            foreach (var c in Normalize(title))
                if (c == query[index] && ++index == query.Length) return true;
            return false;
        }
        return MatchesTitle(Title) || (SteamNames?.GetValueOrDefault("schinese") is { } original && MatchesTitle(original));
    }

    private bool MatchesPinyin(string query)
    {
        if (query.Length < 2 || query.Length > SortName.Length + 1 || !query.All(char.IsAsciiLetterOrDigit))
            return false;

        // 从任意音节起步，每个音节可取任意非空前缀。倒序更新避免同一音节重复消费。
        var matched = new bool[query.Length + 1];
        matched[0] = true;
        foreach (var syllable in Syllables)
        {
            for (var i = query.Length - 1; i >= 0; i--)
            {
                if (!matched[i]) continue;
                if (i > 0) matched[i] = false;
                var length = query.AsSpan(i).CommonPrefixLength(syllable);
                if (i + length == query.Length) return true;
                matched.AsSpan(i + 1, length).Fill(true);
            }
        }

        // 仅对较长的全拼放宽一个字母，限制在完整音节边界，避免短缩写误命中。
        if (query.Length < 5 || !query.All(char.IsAsciiLetter)) return false;
        var full = SortName.AsSpan();
        for (var i = 0; i < Syllables.Length; i++)
        {
            var length = 0;
            for (var j = i; j < Syllables.Length; j++)
            {
                length += Syllables[j].Length;
                if (length > query.Length + 1) break;
                if (length >= query.Length - 1 && WithinOneEdit(full[..length], query))
                    return true;
            }
            full = full[Syllables[i].Length..];
        }
        return false;
    }

    private static bool WithinOneEdit(ReadOnlySpan<char> a, ReadOnlySpan<char> b)
    {
        var common = a.CommonPrefixLength(b);
        a = a[common..];
        b = b[common..];
        if (a.IsEmpty || b.IsEmpty) return true;
        if (a.Length < b.Length) return a.SequenceEqual(b[1..]);
        if (a.Length > b.Length) return a[1..].SequenceEqual(b);
        return a[1..].SequenceEqual(b[1..])
            || (a.Length >= 2 && a[0] == b[1] && a[1] == b[0] && a[2..].SequenceEqual(b[2..]));
    }
}
