using CommunityToolkit.Mvvm.ComponentModel;
using KairosoftGameToolbox.Core.Games;
using KairosoftGameToolbox.Services;
using System.Text.Json;

using KairosoftGameToolbox.Core;

namespace KairosoftGameToolbox.ViewModels;

public sealed partial class SteamLibrary : ObservableObject, IDisposable
{
    private SteamSession? session;
    private CancellationTokenSource? pending;
    private SteamSnapshot? snapshot;
    private SteamLibraryCache? inventory;
    private enum DataSource { Local, Api, ApiEmpty, ApiFailed }
    private DataSource source;
    public string? ApiStatus => !Connected || Scanning ? null : source switch
    {
        DataSource.Api => "同步成功，使用 Steam API 数据",
        DataSource.ApiEmpty => "同步成功，使用本地数据",
        DataSource.ApiFailed => "同步失败，已回退到本地数据",
        _ => "使用本地数据"
    };

    private bool synced;
    private string status = "正在识别…";
    public string Status => status;
    private DateTimeOffset? lastSync;
    private bool WaitingForTime => timeDue.Values.Any(due => due != long.MaxValue);
    public string SyncDetails
    {
        get
        {
            var text = Scanning ? "正在同步游戏库…" : status;
            if (Connected && synced)
            {
                var data = source switch
                {
                    DataSource.Api => "正在使用 Steam API 数据",
                    DataSource.ApiFailed => "Steam API 请求失败，正在使用本地数据",
                    _ => "正在使用本地数据"
                };
                text = $"Steam 连接成功，游戏库同步成功，{data}";
            }
            if (lastSync is { } at) text += $"（上次成功同步时间：{at.ToLocalTime():yyyy-MM-dd HH:mm:ss}）";
            if (WaitingForTime) text += "，正在等待 Steam 更新游玩时间";
            return text;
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
        synced = false;
        status = "正在读取 Steam 游戏库…";
        OnPropertyChanged(string.Empty);
        var complete = false;
        var dataSource = DataSource.Local;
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
                dataSource = web?.LibraryAvailable == true ? DataSource.ApiEmpty : DataSource.ApiFailed;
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
            complete = !readFailed || web?.Times.Count > 0;
            status = complete ? "已同步当前账号" : "未能读取游玩记录";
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
                if (usedApi) dataSource = DataSource.Api;
            }
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException
            or OperationCanceledException or JsonException or System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            complete = false;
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
                source = dataSource;
                if (result == null && current.Account != 0)
                {
                    var seconds = (++failures) switch { 1 => 10, 2 => 30, 3 => 60, _ => 300 };
                    retryAt = Environment.TickCount64 + seconds * 1000;
                }
                else failures = 0;
                snapshot = result;
                synced = result != null && complete;
                if (synced) lastSync = DateTimeOffset.Now;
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
    public void Dispose()
    {
        lifetime.Cancel();
        lifetime.Dispose();
        pending?.Cancel();
        pending = null;
    }
}
