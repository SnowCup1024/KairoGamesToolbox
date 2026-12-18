using System.Text.Json;
using KairosoftGameToolbox.Core;
using KairosoftGameToolbox.Core.Games;

namespace KairosoftGameToolbox.Services;

// 只存工具箱目录中的游戏数据，不保存昵称、密钥或原始接口响应。
internal sealed record SteamLibraryCache(ulong SteamId, Dictionary<uint, SteamGame> Games,
    Dictionary<uint, SteamPlaytime> Times)
{
    private static string FileName(ulong id) => Path.Combine(AppPaths.Root, "Cache", $"library-{id}.json");

    public static SteamLibraryCache? Load(ulong id, Game[] catalog)
    {
        try
        {
            var path = FileName(id);
            if (!File.Exists(path)) return null;
            using var stream = File.OpenRead(path);
            var data = JsonSerializer.Deserialize<SteamLibraryCache>(stream);
            if (data?.SteamId != id || data.Games == null || data.Times == null ||
                data.Games.Count != catalog.Length || catalog.Any(g => data.Games.GetValueOrDefault(g.Appid) == null) ||
                data.Times.Any(p => p.Value == null || data.Games.GetValueOrDefault(p.Key)?.Owned != true))
                return null;
            return data;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            BetaLog.Write("读取游戏库缓存失败", e);
            return null;
        }
    }

    public void Save()
    {
        var path = FileName(SteamId);
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            try
            {
                File.WriteAllBytes(temp, JsonSerializer.SerializeToUtf8Bytes(this));
                File.Move(temp, path, true);
            }
            finally { File.Delete(temp); }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            BetaLog.Write("保存游戏库缓存失败", e);
        }
    }
}
