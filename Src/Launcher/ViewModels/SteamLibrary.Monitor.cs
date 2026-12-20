using KairosoftGameToolbox.Core;
using KairosoftGameToolbox.Core.Games;
using KairosoftGameToolbox.Services;

namespace KairosoftGameToolbox.ViewModels;

public sealed partial class SteamLibrary
{
    private long nextInventoryCheck = Environment.TickCount64 + 300000;
    private sealed record InstallWatch(int Signal, int Rounds, long Until, long Next, int Interval);
    private readonly Dictionary<uint, InstallWatch> installations = [];
    private readonly Dictionary<uint, long> timeDue = [];
    private readonly HashSet<uint> retried = [];
    private bool readingTimes;

    public void WatchInstall(uint id)
    {
        if (lifetime.IsCancellationRequested || !CurrentSession || Installed(id)) return;
        var now = Environment.TickCount64;
        installations[id] = new(InstallSignal(id), 0, now + 600000, now + 4000, 6000);
    }

    // 快速检查与五分钟常规检查合并为一次查询。即使 Steam 没有反馈取消，也只等两轮。
    internal async Task CheckInstallationsAsync()
    {
        if (Scanning || readingTimes || lifetime.IsCancellationRequested ||
            snapshot is not { } original || inventory == null) return;
        var now = Environment.TickCount64;
        var regular = now >= nextInventoryCheck;
        if (regular) nextInventoryCheck = now + 300000;
        List<uint> due = [];
        foreach (var (id, watch) in installations.ToArray())
        {
            if (Installed(id) && InstallDirectory(id) != null || now >= watch.Until || regular && watch.Rounds >= 1)
            {
                installations.Remove(id);
                continue;
            }
            var signal = InstallSignal(id);
            if (!regular && signal == watch.Signal && now < watch.Next) continue;
            due.Add(id);
            installations[id] = watch with
            {
                Signal = signal, Rounds = watch.Rounds + (regular ? 1 : 0),
                Next = now + watch.Interval, Interval = Math.Min(watch.Interval * 2, 120000)
            };
        }
        if ((!regular && due.Count == 0) || !CurrentSession) return;
        var token = lifetime.Token;
        try
        {
            var result = await SteamClient.QueryAsync(regular ? original.Games.Keys.ToArray() : due.ToArray(), token);
            if (token.IsCancellationRequested || Scanning || original != snapshot || inventory == null ||
                result?.SteamId != original.SteamId || !CurrentSession) return;
            var changed = false;
            foreach (var (id, state) in result.Games)
            {
                if (!inventory.Games.TryGetValue(id, out var old)) continue;
                var game = new SteamGame(old.Owned || state.Owned, state.Installed);
                var directory = result.InstallDirectories.GetValueOrDefault(id);
                if (game.Installed && (directory == null || !File.Exists(Path.Combine(directory, LocalGames.DefaultEntry(id))))) continue;
                if (game.Installed) installations.Remove(id);
                if (old == game && directory == InstallDirectory(id)) continue;
                if (directory == null) original.InstallDirectories.Remove(id);
                else original.InstallDirectories[id] = directory;
                original.Games[id] = inventory.Games[id] = game;
                changed = true;
            }
            if (!changed) return;
            inventory.Save();
            Updated?.Invoke();
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception e) { BetaLog.Write("检查 Steam 安装变化失败", e); }
    }

    internal void ObserveGames(GameRuntime runtime)
    {
        if (lifetime.IsCancellationRequested || snapshot == null || inventory == null ||
            session is not { Root: not null } owner) return;
        var now = Environment.TickCount64;
        var waiting = WaitingForTime;
        foreach (var (id, directory) in snapshot.InstallDirectories)
        {
            if (runtime.Status(directory) != "运行中") continue;
            timeDue[id] = long.MaxValue;
            retried.Remove(id);
        }
        foreach (var id in timeDue.Keys.ToArray())
            if (timeDue[id] == long.MaxValue && (InstallDirectory(id) is not { } path || runtime.Status(path) == null))
                timeDue[id] = now + 30000;
        if (waiting != WaitingForTime) OnPropertyChanged(nameof(SyncDetails));
        if (Scanning || readingTimes || timeDue.Count == 0) return;
        var ids = timeDue.Where(p => p.Value <= now).Select(p => p.Key).ToHashSet();
        if (ids.Count > 0) _ = ReadExitedAsync(owner, ids, runtime, lifetime.Token);
    }

    private async Task ReadExitedAsync(SteamSession owner, HashSet<uint> ids, GameRuntime runtime, CancellationToken token)
    {
        readingTimes = true;
        var start = Environment.TickCount64;
        bool Current(uint id) => !token.IsCancellationRequested && session == owner && !Scanning &&
            inventory != null && timeDue.TryGetValue(id, out var due) && due <= start &&
            (InstallDirectory(id) is not { } path || runtime.Status(path) == null);
        void Finish(uint id)
        {
            timeDue.Remove(id);
            retried.Remove(id);
        }
        bool Apply(uint id, SteamPlaytime? row)
        {
            if (row == null || inventory!.Games.GetValueOrDefault(id)?.Owned != true) return false;
            var old = inventory.Times.GetValueOrDefault(id);
            if (row.Minutes < old?.Minutes || row.LastPlayed < old?.LastPlayed) return false;
            var next = new SteamPlaytime(row.Minutes ?? old?.Minutes, row.Fortnight ?? old?.Fortnight,
                row.LastPlayed ?? old?.LastPlayed);
            if (next == old || next.Minutes == null) return false;
            inventory.Times[id] = next;
            return true;
        }
        void Publish()
        {
            inventory!.Save();
            Updated?.Invoke();
        }
        try
        {
            Dictionary<uint, SteamPlaytime> rows = [];
            try { rows = await Task.Run(() => SteamPlaytime.Read(owner.Root!, owner.Account, ids, token), token); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
            { BetaLog.Write("读取退出后的 Steam 游玩时间失败", e); }
            if (!CurrentSession) return;
            HashSet<uint> online = [];
            bool changed = false;
            foreach (var id in ids.Where(Current))
            {
                if (Apply(id, rows.GetValueOrDefault(id)))
                {
                    Finish(id);
                    changed = true;
                }
                else if (retried.Add(id)) timeDue[id] += 60000;
                else online.Add(id);
            }
            if (changed) Publish();
            if (online.Count == 0) return;
            try
            {
                if (!SteamWebApi.HasKey(owner.SteamId)) return;
                var web = await SteamWebApi.LoadAsync(owner.SteamId, online, token, timesOnly: true);
                if (web == null || !CurrentSession) return;
                changed = false;
                foreach (var id in online.Where(Current))
                    changed |= Apply(id, web.Times.GetValueOrDefault(id));
                if (changed) Publish();
            }
            finally
            {
                foreach (var id in online)
                    if (session == owner && timeDue.TryGetValue(id, out var due) && due <= start) Finish(id);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception e) { BetaLog.Write("退出后刷新 Steam 时间失败", e); }
        finally { readingTimes = false; OnPropertyChanged(nameof(SyncDetails)); }
    }

    private static int InstallSignal(uint id)
    {
        try
        {
            using var app = Microsoft.Win32.Registry.CurrentUser.OpenSubKey($@"Software\Valve\Steam\Apps\{id}");
            // Windows 卸载项与 Steam 标记并不一定同时出现。任一变化都提前复查。
            using var uninstall = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(
                $@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Steam App {id}");
            return (app?.GetValue("Installed") is 1 ? 1 : 0) | (uninstall != null ? 2 : 0);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return 0;
        }
    }
}
