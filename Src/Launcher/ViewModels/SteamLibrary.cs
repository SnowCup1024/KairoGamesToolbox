using CommunityToolkit.Mvvm.ComponentModel;
using KairosoftGameToolbox.Core.Games;
using KairosoftGameToolbox.Services;
using System.Text.Json;

using KairosoftGameToolbox.Core;

namespace KairosoftGameToolbox.ViewModels;

public sealed record LibraryTile(Game Game, string Section, SteamPlaytime? Playtime, bool Shared = false)
{
    public string? Badge => Game.Release.ComingSoon ? "即将推出" : Shared ? "来自 Steam 家庭共享" : null;
    public string Title => Game.Title;
    public bool ShowPlaytime => Section is "已安装" or "未安装";
    public string Subtitle
    {
        get
        {
            if (!ShowPlaytime) return Game.DateLabel;
            if (Playtime is not { Minutes: > 0 } and not { Fortnight: > 0 } and not { LastPlayed: not null })
                return "未读取到时间数据";

            var lines = new List<string>(3);
            if (Playtime.Minutes != null) lines.Add($"游戏时间：{Total}");
            lines.Add(Playtime.Fortnight > 0 ? $"（近两周：{Recent}）" : "（近两周没有启动游戏）");
            if (Playtime.LastPlayed is { } last) lines.Add($"最近运行时间 {last.ToLocalTime():yyyy年M月d日}");
            return string.Join('\n', lines);
        }
    }
    public CoverTone Tone => Section switch
    {
        "已安装" => CoverTone.Original,
        "未安装" => CoverTone.Muted,
        _ => CoverTone.Gray
    };
    public string Total => Duration(Playtime?.Minutes);
    public string Recent => Duration(Playtime?.Fortnight);
    public string Last => Playtime?.LastPlayed?.ToLocalTime().ToString("yyyy-MM-dd HH:mm") ?? "—";
    private static string Duration(int? minutes) => minutes switch
    {
        null => "—",
        < 60 => $"{minutes}分钟",
        _ => $"{minutes / 60d:0.#}小时"
    };
}

public sealed class SteamLibrary : ObservableObject, IDisposable
{
    private SteamSession? session;
    private CancellationTokenSource? pending;
    private SteamSnapshot? snapshot;
    private Dictionary<uint, SteamPlaytime> times = [];
    private readonly HashSet<ulong> disabledKeys = [];
    public string? ApiStatus { get; private set; }
    public void EnableKey(ulong id, bool enable)
    {
        if (enable) disabledKeys.Remove(id);
        else disabledKeys.Add(id);
    }

    private string status = "正在识别…";
    public string Status => status;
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
    public ulong? SteamId => snapshot?.SteamId;
    public bool Scanning => pending != null;
    public event Action? Updated;

    public LibraryTile Tile(Game game)
    {
        if (snapshot == null || !snapshot.Games.TryGetValue(game.Appid, out var info)) return new(game, "", null);
        var section = !info.Owned ? "未拥有" : info.Installed ? "已安装" : "未安装";
        return new(game, section, info.Owned ? times.GetValueOrDefault(game.Appid) : null, info.Shared);
    }

    public async Task ScanAsync(Game[] games, bool force)
    {
        var current = SteamSession.Current();
        if (!force && current == session) return;
        PathLabel = DisplayPath(current.Root);
        pending?.Cancel();
        using var request = new CancellationTokenSource();
        pending = request;
        if (session != current)
        {
            var hadSnapshot = snapshot != null;
            session = current;
            snapshot = null;
            times.Clear();
            ApiStatus = null;
            if (hadSnapshot) Updated?.Invoke();
        }
        status = "正在读取 Steam 游戏库…";
        OnPropertyChanged(string.Empty);
        string? apiStatus = null;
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
            SteamWebApi.Data? web = null;
            if (SteamWebApi.HasKey(current.SteamId))
            {
                apiStatus = "未通过归属验证，使用本地数据。";
                if (!disabledKeys.Contains(current.SteamId))
                {
                    try
                    {
                        web = await SteamWebApi.LoadAsync(current.SteamId, request.Token);
                        if (web != null) apiStatus = web.Summary;
                    }
                    catch (Exception)
                    {
                        request.Token.ThrowIfCancellationRequested();
                        apiStatus = "Steam API 验证或连接失败，使用本地数据。";
                    }
                }
            }
            request.Token.ThrowIfCancellationRequested();
            if (web != null)
            {
                if (!string.IsNullOrWhiteSpace(web.Nickname)) result = result with { Nickname = web.Nickname };
                foreach (var (id, game) in result.Games)
                {
                    // 个人清单不含全部临时授权。缺项不能推翻客户端已确认的可用许可。
                    if (web.Owned.Contains(id)) result.Games[id] = game with { Owned = true };
                    else if (game.Owned && web.Shared?.Contains(id) == true) result.Games[id] = game with { Shared = true };
                }
            }
            var owned = result.Games.Where(p => p.Value.Owned).Select(p => p.Key).ToHashSet();
            status = "已同步当前账号";
            try
            {
                records = await Task.Run(() => SteamPlaytime.Read(current.Root, current.Account, owned, request.Token), request.Token);
            }
            catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException)
            {
                BetaLog.Write("读取本地游玩记录失败", e);
                if (web == null) status = "未能读取游玩记录";
            }
            request.Token.ThrowIfCancellationRequested();
            if (web != null)
                foreach (var id in owned)
                    if (web.Times.TryGetValue(id, out var online))
                    {
                        var local = records.GetValueOrDefault(id);
                        records[id] = new(online.Minutes ?? local?.Minutes, online.Fortnight ?? local?.Fortnight,
                            online.LastPlayed ?? local?.LastPlayed);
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
                pending = null;
                if (current != SteamSession.Current())
                {
                    result = null;
                    session = null;
                    PathLabel = DisplayPath(null);
                    status = "Steam 会话已变化";
                }
                ApiStatus = result == null ? null : apiStatus;
                snapshot = result;
                times = result == null ? [] : records;
                OnPropertyChanged(string.Empty);
                Updated?.Invoke();
            }
        }
    }

    public void Dispose()
    {
        pending?.Cancel();
        pending = null;
    }
}
