using KairosoftGameToolbox.Core.Games;
using Microsoft.UI.Xaml.Media.Imaging;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Security.Cryptography;
using System.Text;
using Windows.Graphics.Imaging;

namespace KairosoftGameToolbox.Services;

public sealed partial class CoverService
{
    public sealed record Artwork(BitmapSource Image, BitmapSource? Background = null);
    private readonly Dictionary<string, Task<Artwork?>> artwork = [];

    private static string ArtworkFile(uint appid, Uri hero, bool logo)
    {
        var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(hero.AbsoluteUri)));
        return Path.Combine(Folder, logo ? $"logo-{appid}.{key}.png" : $"hero-{appid}.{key}.jpg");
    }

    // 只保留最近浏览的少量解码结果。后台批量下载不进入此缓存。
    private readonly List<(string File, Artwork Value)> recent = [];

    private static Uri? HeroUri(Game game) =>
        Uri.TryCreate(game.HeroUrl, UriKind.Absolute, out var hero) &&
        hero.Scheme == "https" && hero.IsDefaultPort && hero.Host == "shared.akamai.steamstatic.com" &&
        hero.AbsolutePath.StartsWith($"/store_item_assets/steam/apps/{game.Appid}/", StringComparison.Ordinal)
            ? hero : null;

    public void WarmDetails(Game game)
    {
        if (HeroUri(game) is not { } hero) return;
        // 悬停只预读磁盘，不抢占网络。
        if (File.Exists(ArtworkFile(game.Appid, hero, false))) _ = GetArtworkAsync(game, false);
        if (File.Exists(ArtworkFile(game.Appid, hero, true))) _ = GetArtworkAsync(game, true);
    }

    private async Task<bool> CacheArtworkAsync(Game game, bool logo)
    {
        if (HeroUri(game) is not { } hero) return false;
        var file = ArtworkFile(game.Appid, hero, logo);
        if (File.Exists(file)) return true;

        // 后台取得下载名额后才登记请求，排队中的图片可由详情页先发起。
        await slots.WaitAsync();
        try
        {
            if (current.GetValueOrDefault(game.Appid)?.HeroUrl != game.HeroUrl) return false;
            if (File.Exists(file)) return true;
            if (artwork.TryGetValue(file, out var pending)) await pending;
            else await RequestAsync(game, hero, file, logo, cacheOnly: true);
            return File.Exists(file);
        }
        finally { slots.Release(); }
    }

    public async Task<Artwork?> GetArtworkAsync(Game game, bool logo)
    {
        if (HeroUri(game) is not { } hero) return null;
        var file = ArtworkFile(game.Appid, hero, logo);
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
        return await RequestAsync(game, hero, file, logo, cacheOnly: false);
    }

    private async Task<Artwork?> RequestAsync(Game game, Uri hero, string file, bool logo, bool cacheOnly)
    {
        var task = artwork[file] = LoadArtworkAsync(hero, game.Appid, file, logo, cacheOnly);
        try
        {
            var result = await task;
            if (result != null && !cacheOnly && File.Exists(file))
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

    private async Task<Artwork?> LoadArtworkAsync(Uri hero, uint appid, string file, bool logo, bool cacheOnly)
    {
        try
        {
            if (File.Exists(file))
            {
                try { return await DecodeArtworkAsync(await File.ReadAllBytesAsync(file), logo); }
                catch (Exception) { /* 损坏时重新下载。 */ }
            }
            byte[] bytes;
            if (logo)
            {
                var root = new Uri(hero, $"/store_item_assets/steam/apps/{appid}/");
                try { bytes = await Client.GetByteArrayAsync(new Uri(root, "logo_2x.png" + hero.Query)); }
                catch (HttpRequestException e) when (e.StatusCode == System.Net.HttpStatusCode.NotFound)
                {
                    bytes = await Client.GetByteArrayAsync(new Uri(root, "logo.png" + hero.Query));
                }
            }
            else bytes = await Client.GetByteArrayAsync(hero);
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
                    if (current.GetValueOrDefault(appid)?.HeroUrl != hero.OriginalString) return null;
                    File.Move(temp, file, true);
                }
                finally { File.Delete(temp); }
                foreach (var old in Directory.EnumerateFiles(Folder, Pattern(appid, logo)))
                    if (old != file) File.Delete(old);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            return result;
        }
        catch (Exception)
        {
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
        return new(Bitmap(pixels, width, height), Bitmap(background, 40, 13));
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
        var result = new byte[40 * 13 * 4];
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
            int i = (y * 40 + x) * 4;
            result[i] = (byte)(b / 64);
            result[i + 1] = (byte)(g / 64);
            result[i + 2] = (byte)(r / 64);
            result[i + 3] = 255;
        }
        return result;
    }

    private static void FadeEdges(byte[] pixels, int width)
    {
        int edge = width / 12;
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
