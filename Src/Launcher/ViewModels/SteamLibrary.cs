using CommunityToolkit.Mvvm.ComponentModel;
using KairosoftGameToolbox.Core.Games;
using KairosoftGameToolbox.Services;
using System.Text.Json;

using KairosoftGameToolbox.Core;

namespace KairosoftGameToolbox.ViewModels;

public sealed record LibraryTile(Game Game, string Section, SteamPlaytime? Playtime, bool SteamOwned, bool Local)
{
    public string Title => Game.Title;
    public double TotalSeconds { get; init; }
    public double RecentSeconds { get; init; }
    public DateTimeOffset? Latest { get; init; }

    public string Subtitle(bool compact)
    {
        if (TotalSeconds <= 0 && RecentSeconds <= 0 && Latest == null) return Game.DateLabel;
        var lines = new List<string>(3);
        if (TotalSeconds > 0) lines.Add($"游戏时间：{Summary(TotalSeconds)}");
        lines.Add(RecentSeconds > 0 ? $"（近两周：{Summary(RecentSeconds)}）" : compact ? "（近两周未启动）" : "（近两周没有启动游戏）");
        if (Latest is { } last)
            lines.Add(compact ? $"最近运行 {last.ToLocalTime():yyyy-MM-dd}" : $"最近运行时间 {last.ToLocalTime():yyyy年M月d日}");
        return string.Join('\n', lines);
    }
    public CoverTone Tone => Section switch
    {
        "已安装" => CoverTone.Original,
        "未安装" => CoverTone.Muted,
        _ => CoverTone.Gray
    };
    private static string Summary(double seconds) => seconds < 60 ? "不足1分钟" : Duration(seconds);
    public static string Duration(double seconds) => seconds switch
    {
        < 60 => $"{Math.Floor(seconds)}秒",
        < 3600 => $"{Math.Floor(seconds / 60)}分钟",
        _ => $"{seconds / 3600:0.#}小时"
    };
}
public sealed class SteamLibrary : ObservableObject, IDisposable
{
    private SteamSession? session;
    private CancellationTokenSource? pending;
    private SteamSnapshot? snapshot;
    private SteamLibraryCache? inventory;
    public string? ApiStatus { get; private set; }

    private string status = "正在识别…";
    public string Status => status;
    private DateTimeOffset? lastSync;
    private bool WaitingForTime => timeDue.Values.Any(due => due != long.MaxValue);
    public string SyncDetails
    {
        get
        {
            var source = Scanning ? "正在同步游戏库…" : !Connected ? status :
                status == "已同步当前账号" ? $"客户端已连接，{ApiStatus}" : status;
            var time = lastSync is { } at ? $"上次成功同步游戏库 {at.ToLocalTime():yyyy-MM-dd HH:mm:ss}" : "";
            return string.Join("\n", new[] { source, time, WaitingForTime ? "正在等待 Steam 更新游玩时间" : "" }
                .Where(line => line.Length > 0));
        }
    }
    public bool MissingRoot => session is { Root: null };
    public string PathLabel { get; private set; } = "未检测到 Steam";

    // 注册表路径可能全为小写。仅修正展示，保留会话校验和文件访问用的原路径。
    private static string DisplayPath(string? path)
    {
        if (path == null) return "未检测到 Steam";
        var root = Path.GetPathRoot(path)!;
        var display = root.ToUpperInvariant();
        try
        {
            foreach (var part in path[root.Length..].Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
            {
                var entry = new DirectoryInfo(display).EnumerateDirectories(part)
                    .FirstOrDefault(dir => dir.Name.Equals(part, StringComparison.OrdinalIgnoreCase));
                display = Path.Combine(display, entry?.Name ?? part);
            }
            return display;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return root.ToUpperInvariant() + path[root.Length..];
        }
    }
    public string AccountLabel => snapshot == null ? status : $"{snapshot.Nickname}  ·  {snapshot.SteamId}";
    public bool Connected => snapshot != null;
    public bool HasInventory => inventory != null;
    public ulong? SteamId => snapshot?.SteamId;
    public string? InstallDirectory(uint appId) => snapshot?.InstallDirectories.GetValueOrDefault(appId);
    public bool Installed(uint appId) => inventory?.Games.GetValueOrDefault(appId)?.Installed == true;
    public bool CurrentSession => snapshot != null && session == SteamSession.Current();
    public bool Scanning => pending != null;
    public event Action? Updated;

    public LibraryTile Tile(Game game, bool local)
    {
        var info = inventory?.Games.GetValueOrDefault(game.Appid);
        var owned = info?.Owned == true;
        var section = local || (owned && info!.Installed) ? "已安装" :
            owned ? "未安装" : info == null ? "" : "未拥有";
        return new(game, section, owned ? inventory?.Times.GetValueOrDefault(game.Appid) : null, owned, local);
    }

    public void Restore(Game[] games)
    {
        session = SteamSession.Current();
        if (session.Account != 0) inventory = SteamLibraryCache.Load(session.SteamId, games);
    }

    public async Task ScanAsync(Game[] games, bool force)
    {
        var current = SteamSession.Current();
        if (lifetime.IsCancellationRequested || !force && current == session &&
            (Scanning || snapshot != null || current.Account == 0 || Environment.TickCount64 < retryAt)) return;
        PathLabel = DisplayPath(current.Root);
        pending?.Cancel();
        using var request = new CancellationTokenSource();
        pending = request;
        if (session != current)
        {
            lastSync = null;
            timeDue.Clear();
            retried.Clear();
            installations.Clear();
            failures = 0;
            nextInventoryCheck = Environment.TickCount64 + 300000;
            session = current;
            snapshot = null;
            inventory = current.Account == 0 ? null : SteamLibraryCache.Load(current.SteamId, games);
            Updated?.Invoke();
        }
        ApiStatus = null;
        status = "正在读取 Steam 游戏库…";
        OnPropertyChanged(string.Empty);
        var apiStatus = "使用本地数据";
        SteamSnapshot? result = null;
        Dictionary<uint, SteamPlaytime> records = [];
        try
        {
            if (current.Account == 0 || current.Root == null)
            {
                status = current.Root == null ? "未检测到 Steam" : "请先启动并登录 Steam";
                return;
            }
            var ids = games.Select(g => g.Appid).ToArray();
            result = await SteamClient.QueryAsync(ids, request.Token);
            request.Token.ThrowIfCancellationRequested();
            if (result == null || result.SteamId != current.SteamId || SteamSession.Current() != current)
            {
                result = null;
                status = "无法确认当前 Steam 授权，请登录后重新扫描";
                return;
            }
            var requested = ids.ToHashSet();
            var readFailed = false;
            try
            {
                records = await Task.Run(() => SteamPlaytime.Read(current.Root, current.Account, requested, request.Token), request.Token);
            }
            catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException)
            {
                BetaLog.Write("读取本地游玩记录失败", e);
                readFailed = true;
            }
            request.Token.ThrowIfCancellationRequested();
            if (SteamSession.Current() != current)
            {
                result = null;
                return;
            }
            // 首次使用时先展示客户端结果，已有缓存时保留完整统计直到合并完成。
            var hasKey = SteamWebApi.HasKey(current.SteamId);
            if (hasKey && inventory == null)
            {
                inventory = new(current.SteamId, new(result.Games),
                    records.Where(p => result.Games[p.Key].Owned).ToDictionary());
                inventory.Save();
                Updated?.Invoke();
            }
            SteamWebApi.Data? web = null;
            if (hasKey)
            {
                try
                {
                    web = await SteamWebApi.LoadAsync(current.SteamId, requested, request.Token);
                }
                catch (Exception)
                {
                    // 读取密钥或请求异常时只使用本地数据，不记录敏感内容。
                    request.Token.ThrowIfCancellationRequested();
                }
                apiStatus = web?.LibraryAvailable == true ? "同步成功，使用本地数据" : "同步失败，已回退到本地数据";
            }
            request.Token.ThrowIfCancellationRequested();
            if (web != null)
            {
                if (!string.IsNullOrWhiteSpace(web.Nickname)) result = result with { Nickname = web.Nickname };
                // API 缺项时保留客户端确认的授权。
                foreach (var id in web.Owned)
                    result.Games[id] = result.Games[id] with { Owned = true };
            }
            var owned = result.Games.Where(p => p.Value.Owned).Select(p => p.Key).ToHashSet();
            records = records.Where(p => owned.Contains(p.Key)).ToDictionary();
            status = readFailed && (web == null || web.Times.Count == 0) ? "未能读取游玩记录" : "已同步当前账号";
            if (web != null)
            {
                var usedApi = web.Owned.Count > 0;
                foreach (var id in owned)
                    if (web.Times.TryGetValue(id, out var online))
                    {
                        if (online is { Minutes: null, Fortnight: null, LastPlayed: null }) continue;
                        usedApi = true;
                        var local = records.GetValueOrDefault(id);
                        records[id] = new(online.Minutes ?? local?.Minutes, online.Fortnight ?? local?.Fortnight,
                            online.LastPlayed ?? local?.LastPlayed);
                    }
                if (usedApi) apiStatus = "同步成功，使用 Steam API 数据";
            }
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException
            or OperationCanceledException or JsonException or System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            if (pending == request) BetaLog.Write("同步 Steam 失败", e);
            if (pending == request) status = result == null ? "Steam 查询失败，请重新扫描" : "未能读取游玩记录";
        }
        finally
        {
            if (pending == request)
            {
                if (inventory?.SteamId == current.SteamId && result != null)
                    foreach (var id in timeDue.Keys)
                    {
                        if (result.Games.GetValueOrDefault(id)?.Owned == true && inventory.Times.TryGetValue(id, out var time))
                            records[id] = time;
                        else records.Remove(id);
                    }
                pending = null;
                if (current != SteamSession.Current())
                {
                    result = null;
                    session = null;
                    lastSync = null;
                    installations.Clear();
                    retried.Clear();
                    timeDue.Clear();
                    PathLabel = DisplayPath(null);
                    status = "Steam 会话已变化";
                }
                ApiStatus = result == null ? null : apiStatus;
                if (result == null && current.Account != 0)
                {
                    var seconds = (++failures) switch { 1 => 10, 2 => 30, 3 => 60, _ => 300 };
                    retryAt = Environment.TickCount64 + seconds * 1000;
                }
                else failures = 0;
                snapshot = result;
                if (result != null && status == "已同步当前账号") lastSync = DateTimeOffset.Now;
                if (result == null)
                {
                    // 实时连接失败不影响同账号缓存，但不能跨会话或套用不完整的目录。
                    if (session == null || current.Account == 0 || inventory?.SteamId != current.SteamId ||
                        inventory.Games.Count != games.Length || games.Any(g => !inventory.Games.ContainsKey(g.Appid)))
                        inventory = null;
                    else
                        status = "Steam 同步失败，正在显示缓存";
                }
                else if (inventory == null || inventory.Games.Count != result.Games.Count ||
                    inventory.Times.Count != records.Count ||
                    result.Games.Any(p => inventory.Games.GetValueOrDefault(p.Key) != p.Value) ||
                    records.Any(p => inventory.Times.GetValueOrDefault(p.Key) != p.Value))
                {
                    inventory = new(result.SteamId, result.Games, records);
                    inventory.Save();
                }
                OnPropertyChanged(string.Empty);
                Updated?.Invoke();
            }
        }
    }

    private readonly CancellationTokenSource lifetime = new();
    private int failures;
    private long retryAt;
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
                if (game.Installed && (directory == null || !File.Exists(Path.Combine(directory, "KairoGames.exe")))) continue;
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

    public void Dispose()
    {
        lifetime.Cancel();
        lifetime.Dispose();
        pending?.Cancel();
        pending = null;
    }
}
