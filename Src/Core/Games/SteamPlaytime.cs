using System.Text.RegularExpressions;

namespace KairosoftGameToolbox.Core.Games;

public sealed partial record SteamPlaytime(int? Minutes, int? Fortnight, DateTimeOffset? LastPlayed)
{
    // 仅提取当前账号 Software/Valve/Steam/apps 下指定 AppID 的三个数字字段。
    [GeneratedRegex("""//[^\r\n]*|"(?:[^"\\]|\\.)*"|[{}]|[^\s{}"]+""", RegexOptions.NonBacktracking)]
    private static partial Regex Tokens();

    public static Dictionary<uint, SteamPlaytime> Read(string root, uint account, HashSet<uint> ids, CancellationToken token)
    {
        var path = Path.Combine(root, "userdata", account.ToString(), "config", "localconfig.vdf");
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream);
        var text = reader.ReadToEnd();
        string[] prefix = ["UserLocalConfigStore", "Software", "Valve", "Steam", "apps"];
        var stack = new List<string>();
        var records = new Dictionary<uint, SteamPlaytime>();
        string? key = null;
        uint app = 0;
        foreach (var match in Tokens().EnumerateMatches(text))
        {
            token.ThrowIfCancellationRequested();
            var word = text.AsSpan(match.Index, match.Length);
            if (word.StartsWith("//")) continue;
            if (word.SequenceEqual("{"))
            {
                if (key == null || stack.Count >= 64) throw new InvalidDataException();
                stack.Add(key);
                if (stack.Count == 6 && uint.TryParse(key, out var id) && ids.Contains(id)
                    && stack.Take(5).SequenceEqual(prefix, StringComparer.OrdinalIgnoreCase)) app = id;
                key = null;
            }
            else if (word.SequenceEqual("}"))
            {
                if (key != null || stack.Count == 0) throw new InvalidDataException();
                if (stack.Count == 6) app = 0;
                stack.RemoveAt(stack.Count - 1);
            }
            else
            {
                if (word[0] == '"') word = word[1..^1];
                if (key == null) { key = word.ToString(); continue; }
                if (app != 0 && stack.Count == 6 && long.TryParse(word, out long value) && value >= 0)
                {
                    var row = records.GetValueOrDefault(app) ?? new SteamPlaytime(null, null, null);
                    switch (key.ToLowerInvariant())
                    {
                        case "playtime" when value <= int.MaxValue: records[app] = row with { Minutes = (int)value }; break;
                        case "playtime2wks" when value <= int.MaxValue: records[app] = row with { Fortnight = (int)value }; break;
                        case "lastplayed" when value > 86400 && value <= DateTimeOffset.UtcNow.ToUnixTimeSeconds():
                            records[app] = row with { LastPlayed = DateTimeOffset.FromUnixTimeSeconds(value) };
                            break;
                    }
                }
                key = null;
            }
        }
        if (stack.Count != 0 || key != null) throw new InvalidDataException();
        return records;
    }
}
