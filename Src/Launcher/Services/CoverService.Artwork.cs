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

    private async Task<bool> CacheArtworkAsync(Game game, bool logo)
    {
        if (!Uri.TryCreate(game.HeroUrl, UriKind.Absolute, out var hero)) return false;
        var file = ArtworkFile(game.Appid, hero, logo);
        if (File.Exists(file)) return true;
        await GetArtworkAsync(game, logo, cacheOnly: true);
        return File.Exists(file);
    }

    // 详情大图仅在页面打开期间保留，快速切换时合并同一资源的下载。
    public async Task<Artwork?> GetArtworkAsync(Game game, bool logo, bool cacheOnly = false)
    {
        if (downloads.IsCancellationRequested || !Uri.TryCreate(game.HeroUrl, UriKind.Absolute, out var hero)
            || hero.Scheme != "https" || !hero.IsDefaultPort || hero.Host != "shared.akamai.steamstatic.com"
            || !hero.AbsolutePath.StartsWith($"/store_item_assets/steam/apps/{game.Appid}/", StringComparison.Ordinal))
            return null;

        var prefix = logo ? $"logo-{game.Appid}" : $"hero-{game.Appid}";
        var ext = logo ? "png" : "jpg";
        var file = ArtworkFile(game.Appid, hero, logo);
        if (artwork.TryGetValue(file, out var pending))
        {
            var ready = await pending;
            if (cacheOnly || ready != null || downloads.IsCancellationRequested || !File.Exists(file)) return ready;
            return await ReadCachedArtworkAsync(file, logo, downloads.Token);
        }
        var task = artwork[file] = LoadArtworkAsync(hero, game.Appid, file, $"{prefix}.*.{ext}", logo, cacheOnly, downloads.Token);
        try { return await task; }
        finally { artwork.Remove(file); }
    }

    private static async Task<Artwork?> ReadCachedArtworkAsync(string file, bool logo, CancellationToken token)
    {
        try { return await DecodeArtworkAsync(await File.ReadAllBytesAsync(file, token), logo); }
        catch (Exception) { return null; }
    }

    private async Task<Artwork?> LoadArtworkAsync(Uri hero, uint appid, string file, string pattern,
        bool logo, bool cacheOnly, CancellationToken token)
    {
        await slots.WaitAsync();
        try
        {
            token.ThrowIfCancellationRequested();
            if (File.Exists(file))
            {
                try { return await DecodeArtworkAsync(await File.ReadAllBytesAsync(file, token), logo); }
                catch (Exception) when (!token.IsCancellationRequested) { /* 损坏时重新下载。 */ }
            }
            byte[] bytes;
            if (logo)
            {
                var root = new Uri(hero, $"/store_item_assets/steam/apps/{appid}/");
                try { bytes = await Client.GetByteArrayAsync(new Uri(root, "logo_2x.png" + hero.Query), token); }
                catch (HttpRequestException e) when (e.StatusCode == System.Net.HttpStatusCode.NotFound)
                {
                    bytes = await Client.GetByteArrayAsync(new Uri(root, "logo.png" + hero.Query), token);
                }
            }
            else bytes = await Client.GetByteArrayAsync(hero, token);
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
                    await File.WriteAllBytesAsync(temp, bytes, token);
                    token.ThrowIfCancellationRequested();
                    if (current.GetValueOrDefault(appid)?.HeroUrl != hero.OriginalString) return null;
                    File.Move(temp, file, true);
                }
                finally { File.Delete(temp); }
                foreach (var old in Directory.EnumerateFiles(Folder, pattern))
                    if (old != file) File.Delete(old);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            return result;
        }
        catch (Exception)
        {
            if (token.IsCancellationRequested || cacheOnly) return null;
            try
            {
                var old = Directory.EnumerateFiles(Folder, pattern).FirstOrDefault(path => path != file);
                if (old != null) return await DecodeArtworkAsync(await File.ReadAllBytesAsync(old, token), logo);
            }
            catch (Exception) { }
            return null;
        }
        finally { slots.Release(); }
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

        async Task<WriteableBitmap> ScaleAsync(uint width, bool fade)
        {
            var height = (uint)Math.Round(width * (double)decoder.PixelHeight / decoder.PixelWidth);
            if (height is 0 or > 1536) throw new InvalidDataException();
            var data = await decoder.GetPixelDataAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied,
                new BitmapTransform { ScaledWidth = width, ScaledHeight = height, InterpolationMode = BitmapInterpolationMode.Fant },
                ExifOrientationMode.IgnoreExifOrientation, ColorManagementMode.ColorManageToSRgb);
            var pixels = data.DetachPixelData();
            if (fade) await Task.Run(() => FadeEdges(pixels, (int)width));
            var image = new WriteableBitmap((int)width, (int)height);
            using (var target = image.PixelBuffer.AsStream()) target.Write(pixels);
            image.Invalidate();
            return image;
        }

        // 小图经面积采样后拉伸作柔化底图，前景只在左右边缘渐隐。
        return new(await ScaleAsync(Math.Min(2880u, decoder.PixelWidth), true), await ScaleAsync(40, false));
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
