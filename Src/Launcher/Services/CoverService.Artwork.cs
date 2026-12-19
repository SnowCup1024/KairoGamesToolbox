using KairosoftGameToolbox.Core;
using KairosoftGameToolbox.Core.Games;
using Microsoft.UI.Xaml.Media.Imaging;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Security.Cryptography;
using System.Text;
using Windows.Graphics.Imaging;

namespace KairosoftGameToolbox.Services;

public sealed partial class CoverService
{
    public sealed record Artwork(BitmapSource Image, BitmapSource? Background = null, Windows.UI.Color? Accent = null);
    private readonly Dictionary<string, Task<Artwork?>> artwork = [];

    private static string ArtworkFile(uint appid, Uri asset, bool logo)
    {
        var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(asset.AbsoluteUri)));
        return Path.Combine(Folder, logo ? $"logo-{appid}.{key}.png" : $"hero-{appid}.{key}.jpg");
    }

    // 只保留最近浏览的少量解码结果。后台批量下载不进入此缓存。
    private readonly List<(string File, Artwork Value)> recent = [];

    private static Uri? AssetUri(Game game, bool logo) =>
        Uri.TryCreate(logo ? game.LogoUrl ?? game.HeroUrl : game.HeroUrl, UriKind.Absolute, out var asset) &&
        asset.Scheme == "https" && asset.IsDefaultPort && asset.Host == "shared.akamai.steamstatic.com" &&
        asset.AbsolutePath.StartsWith($"/store_item_assets/steam/apps/{game.Appid}/", StringComparison.Ordinal)
            ? asset : null;

    private bool IsCurrent(uint appid, Uri uri, bool logo) =>
        current.TryGetValue(appid, out var game) && AssetUri(game, logo) == uri;

    private readonly SemaphoreSlim warming = new(1);
    private readonly SemaphoreSlim foreground = new(3);
    private CancellationTokenSource? hover;
    internal bool Suspended { get; private set; }

    public void CancelWarmup() => hover?.Cancel();

    public void Trim(bool deep)
    {
        CancelWarmup();
        recent.Clear();
        if (!deep) return;
        Suspended = true;
        thumbnails.Clear();
        foreach (var key in images.Where(p => p.Value.IsCompleted).Select(p => p.Key).ToArray())
            images.Remove(key);
    }

    public void Resume() => Suspended = false;

    public async Task WarmDetailsAsync(Game game)
    {
        CancelWarmup();
        using var request = new CancellationTokenSource();
        hover = request;
        try
        {
            await Task.Delay(120, request.Token);
            await warming.WaitAsync(request.Token);
            try
            {
                foreach (var logo in new[] { false, true })
                {
                    if (request.IsCancellationRequested || Suspended) return;
                    if (AssetUri(game, logo) is { } uri && File.Exists(ArtworkFile(game.Appid, uri, logo)))
                        await GetArtworkAsync(game, logo, request.Token);
                }
            }
            finally { warming.Release(); }
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested) { }
        finally { if (hover == request) hover = null; }
    }

    private async Task<bool> CacheArtworkAsync(Game game, bool logo)
    {
        if (AssetUri(game, logo) is not { } asset) return false;
        var file = ArtworkFile(game.Appid, asset, logo);
        if (File.Exists(file)) return true;

        // 后台取得下载名额后才登记请求，排队中的图片可由详情页先发起。
        await slots.WaitAsync();
        try
        {
            if (!IsCurrent(game.Appid, asset, logo)) return false;
            if (File.Exists(file)) return true;
            if (artwork.TryGetValue(file, out var pending)) await pending;
            else await RequestAsync(game, asset, file, logo, cacheOnly: true);
            return File.Exists(file);
        }
        finally { slots.Release(); }
    }

    private readonly Dictionary<string, Task<BitmapImage?>> thumbnails = [];

    public async Task<BitmapImage?> GetThumbnailAsync(Game game, bool logo)
    {
        if (AssetUri(game, logo) is not { } asset) return null;
        var file = ArtworkFile(game.Appid, asset, logo);
        if (thumbnails.TryGetValue(file, out var existing)) return await existing;
        var task = thumbnails[file] = ReadThumbnailAsync();
        var image = await task;
        if (image == null && thumbnails.GetValueOrDefault(file) == task) thumbnails.Remove(file);
        return image;

        async Task<BitmapImage?> ReadThumbnailAsync()
        {
            try
            {
                if (!await CacheArtworkAsync(game, logo)) return null;
                using var stream = new MemoryStream(await File.ReadAllBytesAsync(file));
                using var source = stream.AsRandomAccessStream();
                var bitmap = new BitmapImage { DecodePixelWidth = logo ? 168 : 360 };
                await bitmap.SetSourceAsync(source);
                return bitmap;
            }
            catch (Exception error)
            {
                BetaLog.Write($"目录缩略图加载失败 AppID {game.Appid}", error);
                return null;
            }
        }
    }

    public async Task<Artwork?> GetArtworkAsync(Game game, bool logo, CancellationToken token = default)
    {
        if (AssetUri(game, logo) is not { } asset) return null;
        var file = ArtworkFile(game.Appid, asset, logo);
        var index = recent.FindIndex(entry => entry.File == file);
        if (index >= 0)
        {
            var hit = recent[index];
            recent.RemoveAt(index);
            recent.Add(hit);
            return hit.Value;
        }
        if (artwork.TryGetValue(file, out var pending))
        {
            var ready = await pending;
            if (ready != null) return ready;
            // 后台仅校验并写盘，前台复用该文件，不重复下载。
            if (!File.Exists(file)) return await PreviousAsync(game.Appid, logo, file);
            if (artwork.TryGetValue(file, out var reading) && reading != pending) return await reading;
        }
        await foreground.WaitAsync(token);
        try
        {
            if (Suspended || token.IsCancellationRequested) return null;
            if (artwork.TryGetValue(file, out var shared) && await shared is { } loaded) return loaded;
            token.ThrowIfCancellationRequested();
            if (recent.FindLast(entry => entry.File == file).Value is { } cached) return cached;
            return await RequestAsync(game, asset, file, logo, cacheOnly: false);
        }
        finally { foreground.Release(); }
    }

    private async Task<Artwork?> RequestAsync(Game game, Uri asset, string file, bool logo, bool cacheOnly)
    {
        var task = artwork[file] = LoadArtworkAsync(asset, game.Appid, file, logo, cacheOnly);
        try
        {
            var result = await task;
            if (result != null && !Suspended && !cacheOnly && File.Exists(file))
            {
                if (recent.Count >= 6) recent.RemoveAt(0);
                recent.Add((file, result));
            }
            return result;
        }
        finally { if (artwork.GetValueOrDefault(file) == task) artwork.Remove(file); }
    }

    private static string Pattern(uint appid, bool logo) => logo ? $"logo-{appid}.*.png" : $"hero-{appid}.*.jpg";

    private static async Task<Artwork?> PreviousAsync(uint appid, bool logo, string file)
    {
        try
        {
            var old = Directory.EnumerateFiles(Folder, Pattern(appid, logo)).FirstOrDefault(path => path != file);
            if (old != null) return await DecodeArtworkAsync(await File.ReadAllBytesAsync(old), logo);
        }
        catch (Exception) { }
        return null;
    }

    private static async Task<byte[]> DownloadLogoAsync(uint appid, Uri asset)
    {
        // 新版资源的徽标和横幅各有独立目录，旧式资源使用 AppID 根目录。
        var root = new Uri(asset, $"/store_item_assets/steam/apps/{appid}/");
        var candidates = new List<Uri>();
        if (asset.AbsolutePath.EndsWith(".png", StringComparison.Ordinal))
        {
            candidates.Add(asset);
            if (asset.AbsolutePath.EndsWith("_2x.png", StringComparison.Ordinal))
                candidates.Add(new Uri(asset, asset.AbsolutePath.Replace("_2x.png", ".png") + asset.Query));
        }
        candidates.Add(new Uri(root, "logo_2x.png" + asset.Query));
        candidates.Add(new Uri(root, "logo.png" + asset.Query));
        for (int i = 0; ; i++)
        {
            try { return await Client.GetByteArrayAsync(candidates[i]); }
            catch (HttpRequestException e) when (e.StatusCode == System.Net.HttpStatusCode.NotFound && i + 1 < candidates.Count) { }
        }
    }

    private async Task<Artwork?> LoadArtworkAsync(Uri asset, uint appid, string file, bool logo, bool cacheOnly)
    {
        try
        {
            if (File.Exists(file))
            {
                try { return await DecodeArtworkAsync(await File.ReadAllBytesAsync(file), logo); }
                catch (Exception) { /* 损坏时重新下载。 */ }
            }
            var bytes = logo ? await DownloadLogoAsync(appid, asset) : await Client.GetByteArrayAsync(asset);
            // 预下载只解码缩略图验证文件，避免为整个目录创建全分辨率位图。
            Artwork? result = null;
            if (cacheOnly)
            {
                using var stream = new MemoryStream(bytes);
                using var source = stream.AsRandomAccessStream();
                var decoder = await BitmapDecoder.CreateAsync(source);
                await decoder.GetPixelDataAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied,
                    new BitmapTransform { ScaledWidth = 32, ScaledHeight = 16 },
                    ExifOrientationMode.IgnoreExifOrientation, ColorManagementMode.DoNotColorManage);
            }
            else result = await DecodeArtworkAsync(bytes, logo);
            var temp = file + ".tmp";
            try
            {
                Directory.CreateDirectory(Folder);
                try
                {
                    await File.WriteAllBytesAsync(temp, bytes);
                    if (!IsCurrent(appid, asset, logo)) return null;
                    File.Move(temp, file, true);
                }
                finally { File.Delete(temp); }
                foreach (var old in Directory.EnumerateFiles(Folder, Pattern(appid, logo)))
                    if (old != file) File.Delete(old);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            return result;
        }
        catch (Exception error)
        {
            var kind = logo ? "徽标" : "横幅";
            var reason = error is HttpRequestException { StatusCode: { } code } ? $"HTTP {(int)code}" : error.GetType().Name;
            BetaLog.Write($"{kind}加载失败 AppID {appid} · {reason}");
            return cacheOnly ? null : await PreviousAsync(appid, logo, file);
        }
    }

    private static async Task<Artwork> DecodeArtworkAsync(byte[] bytes, bool logo)
    {
        using var stream = new MemoryStream(bytes);
        using var source = stream.AsRandomAccessStream();
        var decoder = await BitmapDecoder.CreateAsync(source);
        if (decoder.PixelWidth is 0 or > 8192 || decoder.PixelHeight is 0 or > 4096)
            throw new InvalidDataException();
        if (logo)
        {
            var bitmap = new BitmapImage { DecodePixelWidth = (int)Math.Min(720u, decoder.PixelWidth) };
            source.Seek(0);
            await bitmap.SetSourceAsync(source);
            return new(bitmap);
        }

        int width = (int)Math.Min(2880u, decoder.PixelWidth);
        int height = (int)Math.Round(width * (double)decoder.PixelHeight / decoder.PixelWidth);
        if (height is 0 or > 1536) throw new InvalidDataException();
        var data = await decoder.GetPixelDataAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied,
            new BitmapTransform { ScaledWidth = (uint)width, ScaledHeight = (uint)height },
            ExifOrientationMode.IgnoreExifOrientation, ColorManagementMode.ColorManageToSRgb);
        var pixels = data.DetachPixelData();
        var background = await Task.Run(() =>
        {
            var small = Downsample(pixels, width, height);
            FadeEdges(pixels, width);
            return small;
        });
        return new(Bitmap(pixels, width, height), Bitmap(background, 60, 13), AccentColor(background));
    }

    // 只统计底图中央的原始采样区。按色相聚类，降低白色天空、黑色描边的权重。
    private static Windows.UI.Color? AccentColor(byte[] background)
    {
        Span<(int Weight, int R, int G, int B)> bins = stackalloc (int, int, int, int)[12];
        bins.Clear();
        int best = 0;
        for (int y = 0; y < 13; y++)
        for (int x = 10; x < 50; x++)
        {
            int i = (y * 60 + x) * 4;
            int b = background[i], g = background[i + 1], r = background[i + 2];
            var high = Math.Max(r, Math.Max(g, b));
            var low = Math.Min(r, Math.Min(g, b));
            int chroma = high - low;
            if (chroma < 18 || high < 48) continue;
            var hue = high == r ? (g - b) / (double)chroma :
                high == g ? 2 + (b - r) / (double)chroma : 4 + (r - g) / (double)chroma;
            var index = ((int)Math.Round(hue * 2) + 12) % 12;
            ref var bin = ref bins[index];
            bin.Weight += chroma;
            bin.R += r * chroma;
            bin.G += g * chroma;
            bin.B += b * chroma;
            if (bin.Weight > bins[best].Weight) best = index;
        }
        var (weight, red, green, blue) = bins[best];
        return weight == 0 ? null : Windows.UI.Color.FromArgb(255,
            (byte)(red / weight), (byte)(green / weight), (byte)(blue / weight));
    }

    private static WriteableBitmap Bitmap(byte[] pixels, int width, int height)
    {
        var image = new WriteableBitmap(width, height);
        using (var target = image.PixelBuffer.AsStream()) target.Write(pixels);
        image.Invalidate();
        return image;
    }

    // 直接从横幅取样生成柔化底图，每个小格平均 8 × 8 个色点，避免再次解码原图。
    private static byte[] Downsample(byte[] pixels, int width, int height)
    {
        // 中央 40 列与主图对齐，左右各镜像延伸 10 列，避免把整张底图横向拉伸。
        var result = new byte[60 * 13 * 4];
        for (int y = 0; y < 13; y++)
        for (int x = 0; x < 40; x++)
        {
            int b = 0, g = 0, r = 0;
            for (int dy = 1; dy < 16; dy += 2)
            for (int dx = 1; dx < 16; dx += 2)
            {
                int row = (16 * y + dy) * height / (16 * 13);
                int col = (16 * x + dx) * width / (16 * 40);
                int offset = (row * width + col) * 4;
                b += pixels[offset];
                g += pixels[offset + 1];
                r += pixels[offset + 2];
            }
            int i = (y * 60 + 10 + x) * 4;
            result[i] = (byte)(b / 64);
            result[i + 1] = (byte)(g / 64);
            result[i + 2] = (byte)(r / 64);
            result[i + 3] = 255;
        }
        for (int y = 0; y < 13; y++)
        for (int x = 0; x < 10; x++)
        {
            var row = result.AsSpan(y * 60 * 4, 60 * 4);
            row.Slice((10 + x) * 4, 4).CopyTo(row.Slice((9 - x) * 4, 4));
            row.Slice((49 - x) * 4, 4).CopyTo(row.Slice((50 + x) * 4, 4));
        }
        return result;
    }

    private static void FadeEdges(byte[] pixels, int width)
    {
        int edge = width / 10;
        for (int row = 0; row < pixels.Length; row += width * 4)
        for (int x = 0; x < edge; x++)
        {
            double t = (double)x / edge;
            double opacity = t * t * (3 - 2 * t);
            for (int c = 0; c < 4; c++)
            {
                int left = row + x * 4 + c, right = row + (width - 1 - x) * 4 + c;
                pixels[left] = (byte)(pixels[left] * opacity);
                pixels[right] = (byte)(pixels[right] * opacity);
            }
        }
    }
}
