using System.Collections.Concurrent;
using System.Runtime.InteropServices.WindowsRuntime;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;

namespace KairosoftGameToolbox.Services;

/// <summary>
/// 从 Steam CDN 加载 600×900 library JPG，资源地址由商店元数据提供。
/// 优先读取用户 Covers 缓存，联网失败后尝试 Steam 本地封面；均不可用时显示占位图。
/// </summary>
public sealed class CoverService
{
    public static CoverService Default { get; } = new();

    private readonly ConcurrentDictionary<uint, Lazy<Task<ImageSource?>>> _imageCache = new();

    private static readonly HttpClient Http = new()
    {
        Timeout = TimeSpan.FromSeconds(20),
        MaxResponseContentBufferSize = 8 * 1024 * 1024,
    };
    private static readonly SteamCoverClient Downloads = new(Http, AppDataPaths.CoversDirectory,
        FindSteamPaths, ValidateImageAsync);

    private static IEnumerable<string> FindSteamPaths()
    {
        var detected = new SteamLibraryService().DetectSteamPath(SettingsService.Instance.Current.SteamPathOverride);
        if (detected != null) yield return detected;
    }

    private static bool HasCoverDimensions(uint width, uint height)
        => (width == 600 && height == 900) || (width == 300 && height == 450);

    private static async Task<bool> ValidateImageAsync(byte[] bytes)
    {
        try
        {
            using var stream = new InMemoryRandomAccessStream();
            await stream.WriteAsync(bytes.AsBuffer());
            stream.Seek(0);
            var decoder = await BitmapDecoder.CreateAsync(stream);
            if (!HasCoverDimensions(decoder.PixelWidth, decoder.PixelHeight)) return false;
            // 完整解码后才写缓存，避免只有 JPEG 文件头的损坏文件持续阻止下载。
            _ = await decoder.GetPixelDataAsync();
            return true;
        }
        catch
        {
            return false;
        }
    }

    private CoverService() { }

    /// <summary>同一游戏在卡片与详情页复用同一张图片；加载失败时允许再次请求。</summary>
    public async Task<ImageSource?> LoadCoverImageAsync(uint appId)
    {
        var lazy = _imageCache.GetOrAdd(
            appId,
            id => new Lazy<Task<ImageSource?>>(() => LoadCoverImageCoreAsync(id)));
        var result = await lazy.Value;
        if (result == null)
        {
            _imageCache.TryRemove(KeyValuePair.Create(appId, lazy));
        }
        return result;
    }

    private static async Task<ImageSource?> LoadCoverImageCoreAsync(uint appId)
    {
        try
        {
            var bytes = await Downloads.DownloadAsync(appId);
            if (bytes == null) return null;
            using var stream = new InMemoryRandomAccessStream();
            await stream.WriteAsync(bytes.AsBuffer());
            stream.Seek(0);
            var image = new BitmapImage();
            await image.SetSourceAsync(stream);
            return image;
        }
        catch
        {
            return null;
        }
    }
}
