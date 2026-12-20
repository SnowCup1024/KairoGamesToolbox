using System.Security.Cryptography;
using KairosoftGameToolbox.Core;

namespace KairosoftGameToolbox.Services;

internal static class ModDependency
{
    public const string Label = "BepInEx 6 · IL2CPP x86 · #794";
    private const string Url = "https://builds.bepinex.dev/projects/bepinex_be/794/BepInEx-Unity.IL2CPP-win-x86-6.0.0-be.794%2B54792c7.zip";
    private const string Digest = "926A28EE84976C8C26A45A3DBC706F5AE8ABDD019DD0ED6BD3F1BEAFC1E6BFDC";
    private static readonly HttpClient Client = new(new HttpClientHandler { AllowAutoRedirect = false })
    {
        Timeout = TimeSpan.FromMinutes(5), MaxResponseContentBufferSize = 40 * 1024 * 1024
    };
    private static string Folder => Path.Combine(AppPaths.Root, "Dependencies");
    private static string Package => Path.Combine(Folder, "BepInEx-Unity.IL2CPP-win-x86-794.zip");

    public static async Task<bool> AvailableAsync()
    {
        if (!Directory.Exists(Folder)) return false;
        AppPaths.CheckDirectory(Folder);
        if (!File.Exists(Package)) return false;
        using var stream = File.OpenRead(Package);
        return Convert.ToHexString(await SHA256.HashDataAsync(stream)) == Digest;
    }

    public static async Task DownloadAsync()
    {
        var data = await Client.GetByteArrayAsync(Url);
        if (Convert.ToHexString(SHA256.HashData(data)) != Digest)
            throw new InvalidDataException();
        Directory.CreateDirectory(Folder);
        AppPaths.CheckDirectory(Folder);
        var temp = Path.Combine(Folder, Path.GetRandomFileName());
        try
        {
            await File.WriteAllBytesAsync(temp, data);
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
