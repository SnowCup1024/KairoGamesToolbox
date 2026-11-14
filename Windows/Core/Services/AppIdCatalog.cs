using System.Globalization;
using System.Text.Json;

namespace KairosoftGameToolbox.Services;

public sealed record CatalogEntry(uint AppId, string Name, string ChineseName, string PinyinName = "",
    string TraditionalChineseName = "", string JapaneseName = "", DateOnly? SteamReleaseDate = null)
{
    public string FullName => $"{ChineseName} ({Name})";
}

/// <summary>
/// 读取 Launcher/Data/KairosoftGames.json（开罗游戏 Steam AppID 表）。
/// 启动器共用内置目录，提供游戏的名称、发售日期及 AppID。
/// </summary>
public sealed class AppIdCatalog
{
    private static readonly Lazy<AppIdCatalog> bundled = new(() => new AppIdCatalog(
        typeof(AppIdCatalog).Assembly.GetManifestResourceStream("GameCatalog.json")));

    private readonly Dictionary<uint, CatalogEntry> _entries = new();

    public static AppIdCatalog Bundled => bundled.Value;

    public IReadOnlyCollection<CatalogEntry> Entries { get; }

    public int Count => _entries.Count;

    public AppIdCatalog(string jsonPath) : this(OpenCatalog(jsonPath)) { }

    private AppIdCatalog(Stream? source)
    {
        using var stream = source;
        var list = new List<CatalogEntry>();
        if (stream != null)
        {
            try
            {
                using var doc = JsonDocument.Parse(stream);
                if (doc.RootElement.TryGetProperty("games", out var games))
                {
                    foreach (var g in games.EnumerateArray())
                    {
                        if (!g.TryGetProperty("appid", out var a) || !g.TryGetProperty("name", out var n)) continue;
                        uint appId = a.GetUInt32();
                        string name = n.GetString() ?? "";
                        string chineseName = g.TryGetProperty("name_zh_cn", out var zh)
                            ? zh.GetString() ?? ""
                            : "";
                        if (string.IsNullOrWhiteSpace(chineseName)) chineseName = name;

                        string pinyinName = g.TryGetProperty("name_pinyin", out var py) ? py.GetString() ?? "" : "";
                        string traditionalName = g.TryGetProperty("name_zh_tw", out var tw) ? tw.GetString() ?? "" : "";
                        string japaneseName = g.TryGetProperty("name_ja", out var ja) ? ja.GetString() ?? "" : "";
                        DateOnly? releaseDate = g.TryGetProperty("steam_release_date", out var date)
                            && date.ValueKind == JsonValueKind.String
                            && DateOnly.TryParseExact(date.GetString(), "yyyy-MM-dd", CultureInfo.InvariantCulture,
                                DateTimeStyles.None, out var parsedDate) ? parsedDate : null;
                        var entry = new CatalogEntry(appId, name, chineseName, pinyinName, traditionalName, japaneseName, releaseDate);
                        list.Add(entry);
                        _entries[appId] = entry;
                    }
                }
            }
            catch
            {
                // 表缺失/损坏时静默降级：只靠文件检测
            }
        }
        Entries = list;
    }

    private static Stream? OpenCatalog(string path)
    {
        try { return File.OpenRead(path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    public CatalogEntry? Find(uint appId) => _entries.GetValueOrDefault(appId);

    public string TryGetPinyinName(uint appId)
        => _entries.TryGetValue(appId, out var entry) ? entry.PinyinName : "";

    public bool Contains(uint appId) => _entries.ContainsKey(appId);

    /// <summary>返回稳定的英文名，供内部排序与日志使用。</summary>
    public string? TryGetName(uint appId)
        => _entries.TryGetValue(appId, out var entry) ? entry.Name : null;

    public string? TryGetChineseName(uint appId)
        => _entries.TryGetValue(appId, out var entry) ? entry.ChineseName : null;
}
