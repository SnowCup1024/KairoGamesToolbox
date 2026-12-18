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

    private static async Task SaveAsync(ulong id, string key)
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

    private static string? BoundKey(ulong id, string data) =>
        data.StartsWith($"{id}:", StringComparison.Ordinal) ? data[(data.IndexOf(':') + 1)..] : null;

    public static async Task CheckAsync(ulong id, string input, Func<string, Task<bool>> confirm)
    {
        var data = input.Length == 0 ? await ReadAsync(id) : input;
        var bound = BoundKey(id, data);
        var key = bound ?? data;
        if (key.Length != 32 || !key.All(char.IsAsciiHexDigit)) throw new InvalidDataException();
        if (bound == null && !await confirm(key)) throw new InvalidDataException();
        if (SteamSession.Current().SteamId != id) throw new OperationCanceledException();
        await ProfileAsync(id, key, default);
        if (SteamSession.Current().SteamId != id) throw new OperationCanceledException();
        if (bound == null) await SaveAsync(id, key);
    }

    private static async Task<string?> ProfileAsync(ulong id, string key, CancellationToken token)
    {
        var profile = await RequestAsync($"ISteamUser/GetPlayerSummaries/v2/?steamids={id}", key, token);
        if (profile.TryGetProperty("players", out var players))
            foreach (var player in players.EnumerateArray())
                if (player.TryGetProperty("steamid", out var user) && user.GetString() == id.ToString())
                    return player.TryGetProperty("personaname", out var name) ? name.GetString() : null;
        throw new JsonException();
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

    // 家庭接口可能不接受个人 Key。只有存在明确的其他持有人且许可未被排除时才标注。
    private static async Task<HashSet<uint>?> FamilyAsync(ulong id, string key, CancellationToken token)
    {
        const string api = "IFamilyGroupsService/";
        var group = await OptionalAsync($"{api}GetFamilyGroupForUser/v1/?steamid={id}", key, token);
        if (group.ValueKind != JsonValueKind.Object) return null;
        if (group.TryGetProperty("is_not_member_of_any_group", out var none) && none.ValueKind == JsonValueKind.True) return [];
        if (!group.TryGetProperty("family_groupid", out var field) || !ulong.TryParse(field.ToString(), out var family) || family == 0)
            return null;
        var result = await OptionalAsync($"{api}GetSharedLibraryApps/v1/?family_groupid={family}&steamid={id}&include_own=true", key, token);
        if (!ArrayField(result, "apps", out var apps)) return null;
        HashSet<uint> shared = [];
        foreach (var app in apps.EnumerateArray())
        {
            if (Number(app, "appid") is not int appid || !ArrayField(app, "owner_steamids", out var owners)
                || owners.GetArrayLength() == 0 || (app.TryGetProperty("exclude_reason", out _) && Number(app, "exclude_reason") != 0))
                continue;
            if (owners.EnumerateArray().All(o => ulong.TryParse(o.ToString(), out var owner) && owner > 76561197960265728UL && owner != id))
                shared.Add((uint)appid);
        }
        return shared;
    }

    public sealed record Data(string? Nickname, HashSet<uint> Owned, Dictionary<uint, SteamPlaytime> Times,
        HashSet<uint>? Shared, string Summary);

    public static async Task<Data?> LoadAsync(ulong id, CancellationToken token)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(12));
        token = deadline.Token;
        var key = BoundKey(id, await ReadAsync(id));
        if (key == null) return null;
        var name = await ProfileAsync(id, key, token);
        var library = OptionalAsync($"IPlayerService/GetOwnedGames/v1/?steamid={id}&include_played_free_games=true", key, token);
        var recent = OptionalAsync($"IPlayerService/GetRecentlyPlayedGames/v1/?steamid={id}", key, token);
        var family = FamilyAsync(id, key, token);
        await Task.WhenAll(library, recent, family);
        HashSet<uint> owned = [];
        Dictionary<uint, SteamPlaytime> times = [];
        string ReadGames(JsonElement response, bool isOwned)
        {
            if (!ArrayField(response, "games", out var games))
                return Number(response, isOwned ? "game_count" : "total_count") == 0 ? "0 款" : "不可用";
            foreach (var game in games.EnumerateArray())
            {
                if (Number(game, "appid") is not int appid || appid == 0) continue;
                var app = (uint)appid;
                if (isOwned) owned.Add(app);
                var old = times.GetValueOrDefault(app);
                var last = Number(game, "rtime_last_played");
                times[app] = new(old?.Minutes ?? Number(game, "playtime_forever"),
                    Number(game, "playtime_2weeks") ?? old?.Fortnight,
                    last is > 86400 && last <= DateTimeOffset.UtcNow.ToUnixTimeSeconds()
                        ? DateTimeOffset.FromUnixTimeSeconds(last.Value) : old?.LastPlayed);
            }
            return $"{games.GetArrayLength()} 款";
        }
        var all = ReadGames(await library, true);
        var fortnight = ReadGames(await recent, false);
        var shared = await family;
        shared?.ExceptWith(owned);
        var fields = $"总时长 {times.Values.Count(t => t.Minutes.HasValue)} 款 · 近期时长 {times.Values.Count(t => t.Fortnight.HasValue)} 款 · 最近运行 {times.Values.Count(t => t.LastPlayed.HasValue)} 款";
        return new(name, owned, times, shared,
            $"Steam API · 游戏库 {all} · 近两周 {fortnight} · 家庭共享{(shared == null ? "不可用" : "已查询")}\n{fields}");
    }
}
