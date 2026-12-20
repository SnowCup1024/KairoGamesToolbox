using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using KairosoftGameToolbox.Core;

namespace KairosoftGameToolbox.Services;

internal static class GameMod
{
    internal const uint Id = 3905010;
    private const string Dll = "KairoMods.GrandGourmet.dll";
    private const string Repository = "https://raw.githubusercontent.com/SnowCup1024/KairoGamesToolbox/main/Mods/Packages/3905010/";
    private static readonly HttpClient Web = new(new HttpClientHandler { AllowAutoRedirect = false })
    {
        Timeout = TimeSpan.FromSeconds(35), MaxResponseContentBufferSize = 4 * 1024 * 1024
    };

    internal sealed record Release(string Version, string Sha256);
    private static int[] Numbers(string version)
    {
        var parts = version.Split('.');
        if (parts.Length != 5 || parts.Any(p => !int.TryParse(p, out int n) || n < 0 || n.ToString() != p))
            throw new InvalidDataException("模组版本号无效。");
        return parts.Select(int.Parse).ToArray();
    }

    internal static bool Newer(string remote, string installed) =>
        Numbers(remote).AsSpan().SequenceCompareTo(Numbers(installed)) > 0;

    internal static async Task<Release> LatestAsync(CancellationToken token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, Repository + "latest.json");
        request.Headers.CacheControl = new() { NoCache = true };
        using var response = await Web.SendAsync(request, token);
        response.EnsureSuccessStatusCode();
        var release = JsonSerializer.Deserialize<Release>(await response.Content.ReadAsByteArrayAsync(token));
        if (release?.Version == null || release.Sha256?.Length != 64) throw new InvalidDataException();
        Numbers(release.Version);
        return release;
    }

    // Only the fixed plugin and verified framework entries may reach the selected copy.
    internal static string Target(string root, string relative)
    {
        AppPaths.CheckDirectory(root);
        var path = root;
        foreach (var part in relative.Split('/', '\\'))
        {
            if (part.Length == 0 || part is "." or ".." || part.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                throw new InvalidDataException();
            path = Path.Combine(path, part);
            if (new FileInfo(path).LinkTarget != null) throw new IOException("模组目录不能包含链接。");
        }
        return path;
    }

    private static string Plugin(string root) => Target(root, "BepInEx/plugins/GrandGourmet/" + Dll);

    internal static string? Installed(string root)
    {
        var file = Plugin(root);
        if (!File.Exists(file)) return null;
        var info = FileVersionInfo.GetVersionInfo(file);
        if (info.OriginalFilename != Dll || info.ProductVersion == null)
            throw new IOException("同名文件不属于此模组，已停止操作。");
        return info.ProductVersion;
    }

    internal static void Remove(string root)
    {
        if (Installed(root) != null) File.Delete(Plugin(root));
    }

    internal static async Task InstallAsync(string root, Release release, CancellationToken token)
    {
        var url = Repository + $"GrandGourmet-{release.Version}.zip";
        var data = await Web.GetByteArrayAsync(url, token).ConfigureAwait(false);
        if (Convert.ToHexString(SHA256.HashData(data)) != release.Sha256)
            throw new InvalidDataException("模组包校验失败。");
        using var package = new ZipArchive(new MemoryStream(data));
        if (package.Entries.Count != 1 || package.Entries[0].FullName != Dll ||
            package.Entries[0].Length is < 1 or > 8388608) throw new InvalidDataException("模组包内容无效。");

        var exe = Target(root, "OPGG.exe");
        if (!File.Exists(exe) || !File.Exists(Target(root, "OPGG_Data/app.info")) ||
            !File.Exists(Target(root, "GameAssembly.dll")))
            throw new InvalidDataException("需要完整的 OPGG.exe 和 IL2CPP 游戏目录。");
        using (var pe = new System.Reflection.PortableExecutable.PEReader(File.OpenRead(exe)))
            if (pe.PEHeaders.CoffHeader.Machine != System.Reflection.PortableExecutable.Machine.I386)
                throw new InvalidDataException("此模组只支持 32 位游戏。");

        var dest = Plugin(root);
        var installed = Installed(root);
        if (installed != null && !Newer(release.Version, installed)) return;
        var temp = Path.Combine(root, Path.GetRandomFileName());
        List<string> created = [];
        try
        {
            package.Entries[0].ExtractToFile(temp);
            var info = FileVersionInfo.GetVersionInfo(temp);
            if (info.ProductVersion != release.Version || info.OriginalFilename != Dll)
                throw new InvalidDataException("模组与发布版本不一致。");
            using var file = File.OpenRead(ModDependency.Package);
            if (Convert.ToHexString(await SHA256.HashDataAsync(file, token)) != ModDependency.Digest)
                throw new InvalidDataException("请在设置中重新下载共用依赖。");
            file.Position = 0;
            using var framework = new ZipArchive(file);
            foreach (var entry in framework.Entries)
            {
                if (entry.Name.Length == 0 || entry.FullName is "changelog.txt" or ".doorstop_version") continue;
                token.ThrowIfCancellationRequested();
                string path = Target(root, entry.FullName);
                using var input = entry.Open();
                if (File.Exists(path))
                {
                    using var existing = File.OpenRead(path);
                    if (!SHA256.HashData(existing).SequenceEqual(SHA256.HashData(input)))
                        throw new IOException($"依赖文件冲突，已保留原文件：{entry.FullName}");
                    continue;
                }
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                using var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
                created.Add(path);
                input.CopyTo(output);
            }
            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            token.ThrowIfCancellationRequested();
            var cfg = Target(root, "BepInEx/config/BepInEx.cfg");
            var original = File.Exists(cfg) ? File.ReadAllBytes(cfg) : null;
            Configure(root, cfg);
            try { ModMenus.Deploy(root, () => File.Move(temp, dest, installed != null)); }
            catch
            {
                if (original == null) File.Delete(cfg);
                else File.WriteAllBytes(cfg, original);
                throw;
            }
        }
        catch
        {
            foreach (var path in created)
                try { File.Delete(path); } catch (Exception ex) { BetaLog.Write("回滚模组依赖失败", ex); }
            throw;
        }
        finally { File.Delete(temp); }
    }

    private static void Configure(string root, string cfg)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(cfg)!);
        var lines = File.Exists(cfg) ? File.ReadAllLines(cfg).ToList() : [];
        // Unity's IL2CPP log delegate fails before the chainloader can load plugins.
        Set("Logging", "UnityLogListening", "false");
        Set("Logging.Console", "Enabled", "false");
        Set("IL2CPP", "UnityBaseLibrariesSource", "");
        var temp = Path.Combine(root, Path.GetRandomFileName());
        try
        {
            File.WriteAllLines(temp, lines);
            File.Move(temp, cfg, true);
        }
        finally { File.Delete(temp); }

        void Set(string section, string key, string value)
        {
            int start = lines.FindIndex(l => l.Trim() == $"[{section}]");
            if (start == -1) { start = lines.Count; lines.Add($"[{section}]"); }
            int i = start + 1;
            string setting = $"{key} = {value}";
            for (; i < lines.Count && !lines[i].TrimStart().StartsWith('['); i++)
            {
                if (lines[i].Split('=', 2)[0].Trim() != key) continue;
                lines[i] = setting;
                return;
            }
            lines.Insert(i, setting);
        }
    }
}
