using KairosoftGameToolbox.Core;
using KairosoftGameToolbox.Core.Games;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Graphics.Imaging;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Security.Cryptography;
using System.Text;

namespace KairosoftGameToolbox.Services;

public enum CoverTone { Original, Muted, Gray }

public sealed partial class CoverService
{
    private static readonly HttpClient Client = new(new HttpClientHandler { AllowAutoRedirect = false })
    {
        Timeout = TimeSpan.FromSeconds(15), MaxResponseContentBufferSize = 8 * 1024 * 1024
    };
    private static string Folder => AppPaths.Covers;
    private readonly SemaphoreSlim slots = new(4);
    private readonly Dictionary<(string Url, CoverTone Tone), Task<ImageSource?>> images = [];
    private readonly Dictionary<uint, string?> current = [];
    private CancellationTokenSource downloads = new();
    public event Action? Cleared;

    private static string FileFor(Game game)
    {
        var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(game.CoverUrl!)));
        return Path.Combine(Folder, $"{game.Appid}.{key}.jpg");
    }

    // 即使游戏不在当前搜索结果内，也要更新已经缓存过的封面。
    public void UpdateCatalog(Game[] games)
    {
        current.Clear();
        foreach (var game in games) current[game.Appid] = game.CoverUrl;
        if (downloads.IsCancellationRequested) return;
        try
        {
            var cached = Files().ToLookup(path => Path.GetFileName(path).Split('.')[0]);
            foreach (var game in games)
            {
                if (game.CoverUrl == null) continue;
                var files = cached[game.Appid.ToString()];
                if (files.Any() && !files.Contains(FileFor(game))) _ = GetAsync(game);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    private static IEnumerable<string> Files()
    {
        AppPaths.CheckDirectory(AppPaths.Root);
        AppPaths.CheckDirectory(Path.GetDirectoryName(Folder)!);
        AppPaths.CheckDirectory(Folder);
        return Directory.EnumerateFiles(Folder, "*.jpg").Concat(Directory.EnumerateFiles(Folder, "logo-*.png"));
    }

    public static (int Count, long Bytes) Usage()
    {
        int count = 0;
        long bytes = 0;
        foreach (var path in Files())
        {
            bytes += new FileInfo(path).Length;
            count++;
        }
        return (count, bytes);
    }

    public async Task ClearAsync()
    {
        if (downloads.IsCancellationRequested) return;
        downloads.Cancel();
        try
        {
            await Task.WhenAll(images.Values.ToArray());
            await Task.WhenAll(artwork.Values.ToArray());
            images.Clear();
            Cleared?.Invoke();
            await Task.Run(() =>
            {
                foreach (var path in Files()) File.Delete(path);
            });
        }
        finally
        {
            downloads.Dispose();
            downloads = new();
        }
    }

    // UI 线程共享加载任务和解码结果，避免滚动回收卡片时反复读盘。
    public async Task<ImageSource?> GetAsync(Game game, CoverTone tone = CoverTone.Original)
    {
        if (downloads.IsCancellationRequested || !Uri.TryCreate(game.CoverUrl, UriKind.Absolute, out var uri)
            || uri.Scheme != "https" || !uri.IsDefaultPort || uri.Host != "shared.akamai.steamstatic.com"
            || !uri.AbsolutePath.StartsWith($"/store_item_assets/steam/apps/{game.Appid}/", StringComparison.Ordinal))
            return null;
        var key = (game.CoverUrl, tone);
        if (images.TryGetValue(key, out var task)) return await task;
        // 同一 URL 的不同显示状态共用磁盘原图，等待正在写入的下载完成。
        var loading = images.FirstOrDefault(p => p.Key.Url == game.CoverUrl && !p.Value.IsCompleted).Value;
        if (images.Count >= 72)
        {
            var oldest = images.FirstOrDefault(pair => pair.Value.IsCompleted).Key;
            if (oldest.Url != null) images.Remove(oldest);
        }
        task = images[key] = LoadAsync(game, uri, tone, loading, downloads.Token);
        var result = await task;
        if (result == null && images.GetValueOrDefault(key) == task) images.Remove(key);
        return result;
    }

    private async Task<ImageSource?> LoadAsync(Game game, Uri uri, CoverTone tone, Task<ImageSource?>? loading, CancellationToken token)
    {
        if (loading != null) await loading;
        await slots.WaitAsync();
        try
        {
            token.ThrowIfCancellationRequested();
            var file = FileFor(game);
            if (File.Exists(file))
            {
                try { return await DecodeAsync(await File.ReadAllBytesAsync(file, token), tone); }
                catch (Exception) when (!token.IsCancellationRequested) { /* 缓存损坏时重新获取。 */ }
            }
            var bytes = await Client.GetByteArrayAsync(uri, token);
            var image = await DecodeAsync(bytes, tone);
            var temp = file + $".{Environment.ProcessId}.tmp";
            try
            {
                Directory.CreateDirectory(Folder);
                try
                {
                    await File.WriteAllBytesAsync(temp, bytes, token);
                    token.ThrowIfCancellationRequested();
                    if (current.GetValueOrDefault(game.Appid) != game.CoverUrl) return null;
                    File.Move(temp, file, true);
                }
                finally { File.Delete(temp); }
                foreach (var old in Directory.EnumerateFiles(Folder, $"{game.Appid}.*.jpg"))
                    if (old != file) File.Delete(old);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                images.Remove((game.CoverUrl!, tone));
            }
            return image;
        }
        catch (Exception) when (!token.IsCancellationRequested)
        {
            // 下载失败时仍可展示原图，但不把原图当作新 URL 的成功结果。
            images.Remove((game.CoverUrl!, tone));
            try
            {
                var previous = Directory.EnumerateFiles(Folder, $"{game.Appid}.*.jpg")
                    .FirstOrDefault(path => path != FileFor(game));
                if (previous != null) return await DecodeAsync(await File.ReadAllBytesAsync(previous, token), tone);
            }
            catch (Exception) { }
            return null;
        }
        catch (Exception) when (token.IsCancellationRequested) { return null; }
        finally { slots.Release(); }
    }

    private static async Task<ImageSource> DecodeAsync(byte[] bytes, CoverTone tone)
    {
        using var stream = new MemoryStream(bytes);
        using var source = stream.AsRandomAccessStream();
        if (tone != CoverTone.Original)
        {
            var decoder = await BitmapDecoder.CreateAsync(source);
            uint width = Math.Min(420u, decoder.PixelWidth);
            uint height = checked((uint)Math.Round(width * (double)decoder.PixelHeight / decoder.PixelWidth));
            if (height is 0 or > 2048) throw new InvalidDataException();
            var pixels = await decoder.GetPixelDataAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied,
                new BitmapTransform { ScaledWidth = width, ScaledHeight = height },
                ExifOrientationMode.IgnoreExifOrientation, ColorManagementMode.ColorManageToSRgb);
            var buffer = pixels.DetachPixelData();
            await Task.Run(() => AdjustColors(buffer, tone == CoverTone.Muted ? 0.25 : 0));
            var cover = new WriteableBitmap((int)width, (int)height);
            using (var target = cover.PixelBuffer.AsStream()) target.Write(buffer);
            cover.Invalidate();
            return cover;
        }
        var image = new BitmapImage { DecodePixelWidth = 420 };
        await image.SetSourceAsync(source);
        return image;
    }

    private static void AdjustColors(byte[] bgra, double saturation)
    {
        for (int i = 0; i < bgra.Length; i += 4)
        {
            var luminance = Math.Round(0.0722 * bgra[i] + 0.7152 * bgra[i + 1] + 0.2126 * bgra[i + 2]);
            for (int channel = i; channel < i + 3; channel++)
                bgra[channel] = (byte)Math.Round(luminance + saturation * (bgra[channel] - luminance));
        }
    }
}
