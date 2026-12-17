using System.Text.Json;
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
        var data = CryptographicBuffer.ConvertStringToBinary(key, BinaryStringEncoding.Utf8);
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

    private static async Task<JsonElement> RequestAsync(string route, string key)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, route);
        request.Headers.Add("x-webapi-key", key);
        using var reply = await Client.SendAsync(request);
        reply.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await reply.Content.ReadAsByteArrayAsync());
        if (!doc.RootElement.TryGetProperty("response", out var response) || response.ValueKind != JsonValueKind.Object)
            throw new JsonException();
        return response.Clone();
    }

    // 资料接口验证请求是否被接受，不能据此证明密钥属于被查询的账号。
    public static async Task<string> CheckAsync(ulong id, string input)
    {
        var key = input.Length == 0 ? await ReadAsync(id) : input;
        var profile = await RequestAsync($"ISteamUser/GetPlayerSummaries/v2/?steamids={id}", key);
        if (!profile.TryGetProperty("players", out var players) || players.ValueKind != JsonValueKind.Array)
            throw new JsonException();
        var hasName = players.EnumerateArray().Any(p => p.GetProperty("steamid").GetString() == id.ToString()
            && p.TryGetProperty("personaname", out var name) && !string.IsNullOrEmpty(name.GetString()));
        if (SteamSession.Current().SteamId != id) throw new OperationCanceledException();
        if (input.Length > 0) await SaveAsync(id, key);

        var owned = InspectGamesAsync(id, key, false);
        var recent = InspectGamesAsync(id, key, true);
        var account = hasName ? "已读取账号昵称和 SteamID" : "未读取到账号昵称";
        return $"{account}。\n{await owned}\n{await recent}";
    }

    private static async Task<string> InspectGamesAsync(ulong id, string key, bool recent)
    {
        var method = recent ? "GetRecentlyPlayedGames" : "GetOwnedGames";
        var label = recent ? "近两周" : "账号游戏库";
        var extra = recent ? "" : "&include_played_free_games=true";
        try
        {
            var result = await RequestAsync($"IPlayerService/{method}/v1/?steamid={id}{extra}", key);
            if (!result.TryGetProperty("games", out var games) || games.ValueKind != JsonValueKind.Array)
            {
                if (result.TryGetProperty(recent ? "total_count" : "game_count", out var count) && count.GetInt32() == 0)
                    return $"{label}返回 0 款。";
                return $"{label}未返回清单，请检查游戏详情隐私设置。";
            }

            int Count(string field, bool positive = false) => games.EnumerateArray().Count(g =>
                g.TryGetProperty(field, out var value) && value.ValueKind == JsonValueKind.Number &&
                value.TryGetInt64(out var number) && number >= (positive ? 1 : 0));
            return recent
                ? $"近两周返回 {games.GetArrayLength()} 款，其中 {Count("playtime_2weeks")} 款有近期时长。"
                : $"账号游戏库返回 {Count("appid", true)} 款，其中 {Count("playtime_forever")} 款有总时长，{Count("rtime_last_played", true)} 款有最近运行时间。";
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JsonException
            or InvalidOperationException or FormatException)
        {
            return $"{label}查询失败，可重新验证。";
        }
    }
}
