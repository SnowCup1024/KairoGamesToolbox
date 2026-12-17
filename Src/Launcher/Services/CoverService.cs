using KairosoftGameToolbox.Core;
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
    private static string Folder => AppPaths.Covers;
    private readonly SemaphoreSlim slots = new(4);
    private readonly Dictionary<string, Task<BitmapImage?>> images = [];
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
        return Directory.EnumerateFiles(Folder, "*.jpg", SearchOption.TopDirectoryOnly);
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
    public async Task<BitmapImage?> GetAsync(Game game)
    {
        if (downloads.IsCancellationRequested || !Uri.TryCreate(game.CoverUrl, UriKind.Absolute, out var uri)
            || uri.Scheme != "https" || !uri.IsDefaultPort || uri.Host != "shared.akamai.steamstatic.com"
            || !uri.AbsolutePath.StartsWith($"/store_item_assets/steam/apps/{game.Appid}/", StringComparison.Ordinal))
            return null;
        if (images.TryGetValue(game.CoverUrl, out var task)) return await task;
        if (images.Count >= 72)
        {
            var oldest = images.FirstOrDefault(pair => pair.Value.IsCompleted).Key;
            if (oldest != null) images.Remove(oldest);
        }
        task = images[game.CoverUrl] = LoadAsync(game, uri, downloads.Token);
        var result = await task;
        if (result == null && images.GetValueOrDefault(game.CoverUrl) == task) images.Remove(game.CoverUrl);
        return result;
    }

    private async Task<BitmapImage?> LoadAsync(Game game, Uri uri, CancellationToken token)
    {
        await slots.WaitAsync();
        try
        {
            token.ThrowIfCancellationRequested();
            var file = FileFor(game);
            if (File.Exists(file))
            {
                try { return await DecodeAsync(await File.ReadAllBytesAsync(file, token)); }
                catch (Exception) when (!token.IsCancellationRequested) { /* 缓存损坏时重新获取。 */ }
            }
            var bytes = await Client.GetByteArrayAsync(uri, token);
            var image = await DecodeAsync(bytes);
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
                images.Remove(game.CoverUrl!);
            }
            return image;
        }
        catch (Exception) when (!token.IsCancellationRequested)
        {
            // 下载失败时仍可展示原图，但不把原图当作新 URL 的成功结果。
            images.Remove(game.CoverUrl!);
            try
            {
                var previous = Directory.EnumerateFiles(Folder, $"{game.Appid}.*.jpg")
                    .FirstOrDefault(path => path != FileFor(game));
                if (previous != null) return await DecodeAsync(await File.ReadAllBytesAsync(previous, token));
            }
            catch (Exception) { }
            return null;
        }
        catch (Exception) when (token.IsCancellationRequested) { return null; }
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
