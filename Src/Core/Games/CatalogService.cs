using System.Text.Json;

namespace KairosoftGameToolbox.Core.Games;

public sealed record CatalogSync(string Status, DateTimeOffset ConfirmedAt, DateTimeOffset? FailedSince);
public sealed record Catalog(int SchemaVersion, CatalogSync Sync, DateTimeOffset UpdatedAt, Game[] Games);

public sealed class CatalogService
{
    private const string Endpoint = "https://raw.githubusercontent.com/SnowCup1024/KairoGamesToolbox/main/Catalog/games.json";
    private static readonly HttpClient Client = new()
    {
        Timeout = TimeSpan.FromSeconds(15), MaxResponseContentBufferSize = 4 * 1024 * 1024
    };
    private static readonly JsonSerializerOptions Options = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };
    private static readonly string Cache = Path.Combine(Environment.GetFolderPath(
        Environment.SpecialFolder.LocalApplicationData), "KairoGamesToolbox", "Catalog", "games.json");

    private static Catalog Parse(Stream stream)
    {
        var data = JsonSerializer.Deserialize<Catalog>(stream, Options);
        if (data is not { SchemaVersion: 1, Games.Length: > 0, Sync.Status: "ok" or "failed" }
            || data.Sync.ConfirmedAt == default || data.UpdatedAt == default
            || data.Games.Any(g => g is not { Appid: > 0, Release: not null, Names: not null }
                || g.Names.Values.Any(string.IsNullOrWhiteSpace)
                || !g.Names.ContainsKey("schinese") || !g.Names.ContainsKey("english")
                || g.Release.Timestamp is < 0 or > 253402300799)
            || data.Games.DistinctBy(g => g.Appid).Count() != data.Games.Length)
            throw new InvalidDataException("目录格式不兼容或内容不完整。");
        return data;
    }

    public Catalog Local()
    {
        using var resource = typeof(CatalogService).Assembly.GetManifestResourceStream("games.json")!;
        var bundled = Parse(resource);
        try
        {
            if (!File.Exists(Cache)) return bundled;
            using var stream = File.OpenRead(Cache);
            var cached = Parse(stream);
            return cached.UpdatedAt >= bundled.UpdatedAt ? cached : bundled;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
        {
            return bundled;
        }
    }

    public async Task<(Catalog Data, bool Cached)> DownloadAsync(Catalog current, CancellationToken token)
    {
        var bytes = await Client.GetByteArrayAsync(Endpoint, token).ConfigureAwait(false);
        using var stream = new MemoryStream(bytes);
        var remote = Parse(stream);
        if (remote.UpdatedAt < current.UpdatedAt) throw new InvalidDataException("远端目录早于本地版本。");
        if (remote.UpdatedAt == current.UpdatedAt && remote.Sync == current.Sync) return (current, true);

        var temp = Cache + "." + Environment.ProcessId + ".tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Cache)!);
            await File.WriteAllBytesAsync(temp, bytes, token).ConfigureAwait(false);
            File.Move(temp, Cache, true);
            return (remote, true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return (remote, false);
        }
    }
}
