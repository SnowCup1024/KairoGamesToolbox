using KairosoftGameToolbox.Core.Games;
using Microsoft.UI.Xaml.Media.Imaging;
using System.Security.Cryptography;
using System.Text;

namespace KairosoftGameToolbox.Services;

public sealed class CoverService
{
    private static readonly HttpClient Client = new(new HttpClientHandler { AllowAutoRedirect = false })
    {
        Timeout = TimeSpan.FromSeconds(15), MaxResponseContentBufferSize = 8 * 1024 * 1024
    };
    private static readonly string Folder = Path.Combine(Environment.GetFolderPath(
        Environment.SpecialFolder.LocalApplicationData), "KairoGamesToolbox", "Covers");
    private readonly SemaphoreSlim slots = new(4);
    private readonly Dictionary<string, Task<BitmapImage?>> images = [];

    // UI 线程共享加载任务和解码结果，避免滚动回收卡片时反复读盘。
    public async Task<BitmapImage?> GetAsync(Game game)
    {
        if (!Uri.TryCreate(game.CoverUrl, UriKind.Absolute, out var uri)
            || uri.Scheme != "https" || !uri.IsDefaultPort || uri.Host != "shared.akamai.steamstatic.com"
            || !uri.AbsolutePath.StartsWith($"/store_item_assets/steam/apps/{game.Appid}/", StringComparison.Ordinal))
            return null;
        if (images.TryGetValue(game.CoverUrl, out var task)) return await task;
        if (images.Count >= 72)
        {
            var oldest = images.FirstOrDefault(pair => pair.Value.IsCompleted).Key;
            if (oldest != null) images.Remove(oldest);
        }
        task = images[game.CoverUrl] = LoadAsync(uri);
        var result = await task;
        if (result == null) images.Remove(game.CoverUrl);
        return result;
    }

    private async Task<BitmapImage?> LoadAsync(Uri uri)
    {
        await slots.WaitAsync();
        try
        {
            var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(uri.AbsoluteUri)));
            var file = Path.Combine(Folder, key + ".jpg");
            if (File.Exists(file))
            {
                try { return await DecodeAsync(await File.ReadAllBytesAsync(file)); }
                catch (Exception) { /* 缓存损坏时重新获取。 */ }
            }
            var bytes = await Client.GetByteArrayAsync(uri);
            var image = await DecodeAsync(bytes);
            try
            {
                Directory.CreateDirectory(Folder);
                await File.WriteAllBytesAsync(file, bytes);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            return image;
        }
        catch (Exception) { return null; } // 单张封面不可用时保留占位图。
        finally { slots.Release(); }
    }

    private static async Task<BitmapImage> DecodeAsync(byte[] bytes)
    {
        using var stream = new MemoryStream(bytes);
        using var source = stream.AsRandomAccessStream();
        var image = new BitmapImage { DecodePixelWidth = 420 };
        await image.SetSourceAsync(source);
        return image;
    }
}
