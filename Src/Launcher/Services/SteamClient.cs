using Microsoft.Win32;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;

using KairosoftGameToolbox.Core;

namespace KairosoftGameToolbox.Services;

internal sealed record SteamSession(string? Root = null, int Pid = 0, uint Account = 0)
{
    public ulong SteamId => 76561197960265728UL + Account;

    private const string Preferences = @"HKEY_CURRENT_USER\Software\KairoGamesToolbox";
    public static string? ManualRoot => Registry.GetValue(Preferences, "SteamRoot", null) as string;
    public static void SetRoot(string? path) => Registry.SetValue(Preferences, "SteamRoot", path ?? "");

    public static bool IsInstallation(string path) =>
        Path.IsPathFullyQualified(path) && !path.StartsWith(@"\\") && !path.StartsWith("//")
        && File.Exists(Path.Combine(path, "steam.exe")) && File.Exists(Path.Combine(path, "steamclient64.dll"));

    public static SteamSession Current()
    {
        string? root = null;
        try
        {
            using var steam = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam");
            var manual = ManualRoot;
            var path = string.IsNullOrEmpty(manual) ? steam?.GetValue("SteamPath") as string : manual;
            if (path == null || !Path.IsPathFullyQualified(path)
                || path.StartsWith(@"\\") || path.StartsWith("//")) return new();
            var exe = Path.GetFullPath(Path.Combine(path, "steam.exe"));
            if (!IsInstallation(path)) return new();
            root = Path.GetDirectoryName(exe);
            using var active = steam?.OpenSubKey("ActiveProcess");
            if (active?.GetValue("ActiveUser") is not int id || id == 0 ||
                active.GetValue("pid") is not int pid || pid <= 0) return new(root);
            using var process = Process.GetProcessById(pid);
            if (!string.Equals(process.MainModule?.FileName, exe, StringComparison.OrdinalIgnoreCase)
                || process.HasExited) return new(root);
            return new(root, pid, unchecked((uint)id));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException
            or System.Security.SecurityException or System.ComponentModel.Win32Exception or InvalidOperationException
            or NotSupportedException)
        {
            return new(root);
        }
    }
}

internal sealed record SteamGame(bool Owned, bool Installed);
// 路径仅随当前会话传回，不写入用于展示的 SteamLibraryCache。
internal sealed record SteamSnapshot(ulong SteamId, string Nickname, Dictionary<uint, SteamGame> Games,
    Dictionary<uint, string> InstallDirectories);

// 原生接口限定 Windows x64，在同一 EXE 的独立进程里执行，避免客户端异常影响界面。
internal static class SteamClient
{
    public const string Worker = "--steam-inventory";

    public static async Task<SteamSnapshot?> QueryAsync(uint[] ids, CancellationToken token)
    {
        using var worker = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, Worker)
        {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardInput = true, RedirectStandardOutput = true
        })!;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(20));
        try
        {
            var response = worker.StandardOutput.ReadToEndAsync(timeout.Token);
            await JsonSerializer.SerializeAsync(worker.StandardInput.BaseStream, ids, cancellationToken: timeout.Token);
            worker.StandardInput.Close();
            await worker.WaitForExitAsync(timeout.Token);
            var output = await response;
            if (worker.ExitCode != 0) return null;
            // 客户端可能向标准输出写诊断信息，只解析本次查询的结果行。
            var line = output.Split('\n').LastOrDefault(s => s.StartsWith("KGT:", StringComparison.Ordinal));
            if (line == null) return null;
            var result = JsonSerializer.Deserialize<SteamSnapshot>(line.AsSpan(4));
            return result != null && result.Games.Count == ids.Length && ids.All(result.Games.ContainsKey)
                ? result : null;
        }
        finally
        {
            if (!worker.HasExited) worker.Kill();
        }
    }

    public static int RunWorker()
    {
        try
        {
            var session = SteamSession.Current();
            if (session.Account == 0) return 1;
            var ids = JsonSerializer.Deserialize<uint[]>(Console.OpenStandardInput());
            if (ids is not { Length: > 0 }) return 1;
            var result = Read(session, ids);
            if (result == null || SteamSession.Current() != session) return 1;
            using var output = Console.OpenStandardOutput();
            output.Write("\nKGT:"u8);
            JsonSerializer.Serialize(output, result);
            output.WriteByte(10);
            return 0;
        }
        catch (Exception error) { BetaLog.Write("Steam 查询子进程异常", error); return 1; }
    }

    // 固定接口版本和虚表序号，不尝试其他版本。Windows x64 的 CSteamID 由调用方提供返回缓冲区。
    private static unsafe nint Slot(nint instance, int index) => (*(nint**)instance)[index];

    private static unsafe bool Matches(nint user, ulong expected)
    {
        ulong id = 0;
        if (((delegate* unmanaged<nint, byte>)Slot(user, 1))(user) == 0) return false;
        ((delegate* unmanaged<nint, ulong*, nint>)Slot(user, 2))(user, &id);
        return id == expected;
    }

    private static unsafe SteamSnapshot? Read(SteamSession session, uint[] ids)
    {
        var dll = NativeLibrary.Load(Path.Combine(session.Root!, "steamclient64.dll"),
            typeof(SteamClient).Assembly, DllImportSearchPath.UseDllDirectoryForDependencies | DllImportSearchPath.System32);
        var factory = (delegate* unmanaged<byte*, nint, nint>)NativeLibrary.GetExport(dll, "CreateInterface");
        nint client;
        fixed (byte* version = "SteamClient018"u8) client = factory(version, 0);
        if (client == 0) return null;
        int pipe = ((delegate* unmanaged<nint, int>)Slot(client, 0))(client);
        if (pipe == 0) return null;
        int handle = 0;
        try
        {
            handle = ((delegate* unmanaged<nint, int, int>)Slot(client, 2))(client, pipe);
            if (handle == 0) return null;
            nint Interface(int index, ReadOnlySpan<byte> name)
            {
                fixed (byte* p = name)
                    return ((delegate* unmanaged<nint, int, int, byte*, nint>)Slot(client, index))(client, handle, pipe, p);
            }
            var user = Interface(5, "SteamUser017"u8);
            if (user == 0 || !Matches(user, session.SteamId)) return null;
            var friends = Interface(8, "SteamFriends017"u8);
            var apps = Interface(15, "STEAMAPPS_INTERFACE_VERSION008"u8);
            if (apps == 0 || friends == 0) return null;
            var nickname = Marshal.PtrToStringUTF8(((delegate* unmanaged<nint, nint>)Slot(friends, 0))(friends));
            var subscribed = (delegate* unmanaged<nint, uint, byte>)Slot(apps, 6);
            var getInstallDir = (delegate* unmanaged<nint, uint, byte*, uint, uint>)Slot(apps, 18);
            var installed = (delegate* unmanaged<nint, uint, byte>)Slot(apps, 19);
            Dictionary<uint, SteamGame> games = new();
            Dictionary<uint, string> directories = new();
            const int capacity = 4096;
            byte* buffer = stackalloc byte[capacity];
            foreach (uint id in ids)
            {
                var isInstalled = installed(apps, id) != 0;
                games.Add(id, new(subscribed(apps, id) != 0, isInstalled));
                if (!isInstalled) continue;
                var length = getInstallDir(apps, id, buffer, capacity);
                if (length == 0 || length >= capacity - 1) continue;
                var path = Marshal.PtrToStringUTF8((nint)buffer, (int)length).TrimEnd('\0');
                if (Path.IsPathFullyQualified(path) && !path.StartsWith(@"\\") && Directory.Exists(path))
                    directories[id] = Path.TrimEndingDirectorySeparator(path);
            }
            return Matches(user, session.SteamId) ? new(session.SteamId, nickname ?? "", games, directories) : null;
        }
        finally
        {
            if (handle != 0) ((delegate* unmanaged<nint, int, int, void>)Slot(client, 4))(client, pipe, handle);
            ((delegate* unmanaged<nint, int, byte>)Slot(client, 1))(client, pipe);
        }
    }
}
