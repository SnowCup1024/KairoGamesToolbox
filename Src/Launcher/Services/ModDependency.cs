using System.Security.Cryptography;
using KairosoftGameToolbox.Core;

namespace KairosoftGameToolbox.Services;

internal readonly record struct Transfer(long Bytes, long Total, double Rate)
{
    public double Percent => 100d * Bytes / Total;
    public string Label => $"{Percent:0}%   ·   {Bytes / 1048576d:F1} / {Total / 1048576d:F1} MiB   ·   " +
        (Rate >= 1048576 ? $"{Rate / 1048576:F1} MiB/s" : $"{Rate / 1024:F0} KiB/s");
}

internal static class ModDependency
{
    public const string Label = "BepInEx 6 · IL2CPP x86 · #794";
    private const string Url = "https://builds.bepinex.dev/projects/bepinex_be/794/BepInEx-Unity.IL2CPP-win-x86-6.0.0-be.794%2B54792c7.zip";
    internal const string Digest = "926A28EE84976C8C26A45A3DBC706F5AE8ABDD019DD0ED6BD3F1BEAFC1E6BFDC";
    private static readonly HttpClient Client = new(new HttpClientHandler { AllowAutoRedirect = false })
    {
        Timeout = TimeSpan.FromMinutes(5), MaxResponseContentBufferSize = 40 * 1024 * 1024
    };
    private static string Folder => Path.Combine(AppPaths.Root, "Dependencies");
    internal static string Package => Path.Combine(Folder, "BepInEx-Unity.IL2CPP-win-x86-794.zip");

    public static async Task<bool> AvailableAsync()
    {
        if (!Directory.Exists(Folder)) return false;
        AppPaths.CheckDirectory(Folder);
        if (!File.Exists(Package)) return false;
        using var stream = File.OpenRead(Package);
        return Convert.ToHexString(await SHA256.HashDataAsync(stream)) == Digest;
    }

    public static async Task DownloadAsync(IProgress<Transfer> progress, CancellationToken cancellation)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        timeout.CancelAfter(TimeSpan.FromMinutes(5));
        var token = timeout.Token;
        Directory.CreateDirectory(Folder);
        AppPaths.CheckDirectory(Folder);
        var temp = Path.Combine(Folder, Path.GetRandomFileName());
        try
        {
            using var response = await Client.GetAsync(Url, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            const long length = 37564750;
            await using var input = await response.Content.ReadAsStreamAsync(token);
            await using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, true))
            {
                using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                var buffer = new byte[65536];
                long count = 0, previous = 0, last = Environment.TickCount64;
                while (await input.ReadAsync(buffer, token) is int n && n > 0)
                {
                    count += n;
                    if (count > length) throw new InvalidDataException();
                    await output.WriteAsync(buffer.AsMemory(0, n), token);
                    hash.AppendData(buffer, 0, n);
                    long now = Environment.TickCount64;
                    if (now - last < 250 && count != length) continue;
                    progress.Report(new(count, length, (count - previous) * 1000d / Math.Max(1, now - last)));
                    previous = count;
                    last = now;
                }
                if (count != length || Convert.ToHexString(hash.GetHashAndReset()) != Digest)
                    throw new InvalidDataException();
            }
            token.ThrowIfCancellationRequested();
            File.Move(temp, Package, true);
        }
        finally { File.Delete(temp); }
    }

    public static void Remove()
    {
        AppPaths.CheckDirectory(Folder);
        File.Delete(Package);
    }
}
