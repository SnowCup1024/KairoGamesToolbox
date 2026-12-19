using System.Text.Json;
using KairosoftGameToolbox.Core.Games;
using KairosoftGameToolbox.Core;
using Windows.Security.Cryptography;
using Windows.Security.Cryptography.DataProtection;

namespace KairosoftGameToolbox.Services;

internal static class SteamWebApi
{
    private static readonly HttpClient Client = new(new HttpClientHandler
    {
        AllowAutoRedirect = false, UseCookies = false
    })
    {
        BaseAddress = new Uri("https://api.steampowered.com/"),
        Timeout = TimeSpan.FromSeconds(12)
    };

    private static string KeyPath(ulong id) => Path.Combine(AppPaths.Root, "Settings", $"steam-{id}.bin");

    public static bool HasKey(ulong id) => File.Exists(KeyPath(id));

    public static void Remove(ulong id) => File.Delete(KeyPath(id));

    private static async Task<string> ReadAsync(ulong id)
    {
        var bytes = await File.ReadAllBytesAsync(KeyPath(id));
        var data = await new DataProtectionProvider().UnprotectAsync(CryptographicBuffer.CreateFromByteArray(bytes));
        return CryptographicBuffer.ConvertBinaryToString(BinaryStringEncoding.Utf8, data);
    }

    public static async Task SaveAsync(ulong id, string key)
    {
        var data = CryptographicBuffer.ConvertStringToBinary($"{id}:{key}", BinaryStringEncoding.Utf8);
        var encrypted = await new DataProtectionProvider("LOCAL=user").ProtectAsync(data);
        CryptographicBuffer.CopyToByteArray(encrypted, out var bytes);
        var path = KeyPath(id);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + "." + Environment.ProcessId + ".tmp";
        try
        {
            await File.WriteAllBytesAsync(temp, bytes);
            File.Move(temp, path, true);
        }
        finally { File.Delete(temp); }
    }

    private static async Task<JsonElement> RequestAsync(string route, string key, CancellationToken token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, route);
        request.Headers.Add("x-webapi-key", key);
        using var reply = await Client.SendAsync(request, token);
        reply.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await reply.Content.ReadAsByteArrayAsync());
        if (!doc.RootElement.TryGetProperty("response", out var response) || response.ValueKind != JsonValueKind.Object)
            throw new JsonException();
        return response.Clone();
    }

    private static async Task<string?> ProfileAsync(ulong id, string key, CancellationToken token)
    {
        var profile = await OptionalAsync($"ISteamUser/GetPlayerSummaries/v2/?steamids={id}", key, token);
        if (ArrayField(profile, "players", out var players))
            foreach (var player in players.EnumerateArray())
                if (player.TryGetProperty("steamid", out var user) && user.GetString() == id.ToString())
                    return player.TryGetProperty("personaname", out var name) ? name.GetString() : null;
        return null;
    }

    private static async Task<JsonElement> OptionalAsync(string route, string key, CancellationToken token)
    {
        try { return await RequestAsync(route, key, token); }
        catch (Exception e) when (
            e is HttpRequestException or OperationCanceledException or JsonException or InvalidOperationException)
        {
            return default;
        }
    }

    private static bool ArrayField(JsonElement obj, string field, out JsonElement items)
    {
        items = default;
        return obj.ValueKind == JsonValueKind.Object && obj.TryGetProperty(field, out items)
            && items.ValueKind == JsonValueKind.Array;
    }

    private static int? Number(JsonElement obj, string field) =>
        obj.ValueKind == JsonValueKind.Object && obj.TryGetProperty(field, out var value)
        && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var n) && n >= 0 ? n : null;

    public sealed record Data(string? Nickname, HashSet<uint> Owned, Dictionary<uint, SteamPlaytime> Times,
        bool LibraryAvailable);

    public static async Task<Data?> LoadAsync(ulong id, IReadOnlySet<uint> catalog, CancellationToken token, bool timesOnly = false)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(12));
        token = deadline.Token;
        var data = await ReadAsync(id);
        // 5.1 的加密内容只有密钥，5.2 起另含本机保存时的账号前缀。
        var prefix = $"{id}:";
        var key = data.StartsWith(prefix, StringComparison.Ordinal) ? data[prefix.Length..]
            : data.Contains(':') ? null : data;
        if (key == null) return null;
        var name = timesOnly ? Task.FromResult<string?>(null) : ProfileAsync(id, key, token);
        var library = OptionalAsync($"IPlayerService/GetOwnedGames/v1/?steamid={id}&include_played_free_games=true", key, token);
        var recent = timesOnly ? Task.FromResult(default(JsonElement)) : OptionalAsync($"IPlayerService/GetRecentlyPlayedGames/v1/?steamid={id}", key, token);
        await Task.WhenAll(name, library, recent);
        HashSet<uint> owned = [];
        Dictionary<uint, SteamPlaytime> times = [];
        bool ReadGames(JsonElement response, bool isOwned)
        {
            if (!ArrayField(response, "games", out var games))
                return Number(response, isOwned ? "game_count" : "total_count") == 0;
            foreach (var game in games.EnumerateArray())
            {
                if (Number(game, "appid") is not int appid || appid == 0) continue;
                var app = (uint)appid;
                if (!catalog.Contains(app)) continue;
                if (isOwned) owned.Add(app);
                var old = times.GetValueOrDefault(app);
                var last = Number(game, "rtime_last_played");
                times[app] = new(old?.Minutes ?? Number(game, "playtime_forever"),
                    Number(game, "playtime_2weeks") ?? old?.Fortnight,
                    last is > 86400 && last <= DateTimeOffset.UtcNow.ToUnixTimeSeconds()
                        ? DateTimeOffset.FromUnixTimeSeconds(last.Value) : old?.LastPlayed);
            }
            return true;
        }
        var available = ReadGames(await library, true);
        ReadGames(await recent, false);
        return new(await name, owned, times, available);
    }
}
