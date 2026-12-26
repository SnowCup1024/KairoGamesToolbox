using CommunityToolkit.Mvvm.ComponentModel;
using KairosoftGameToolbox.Core.Games;
using KairosoftGameToolbox.Core.Settings;
using System.Text.Json;

using KairosoftGameToolbox.Core;

namespace KairosoftGameToolbox.ViewModels;

public sealed class LibraryViewModel : ObservableObject
{
    private readonly CatalogService service;
    private readonly SettingsStore settings;
    public SteamLibrary Steam { get; }

    internal Services.PlaytimeGroups Groups { get; } = new();

    internal void ChangeGroup(uint id, string[] selected, HashSet<string> history, string[] active, bool split)
    {
        if (split) Groups.Split(id, Groups.Key(id, selected[0]), active);
        else Groups.Merge(id, selected, history);
        Filter();
    }

    public Services.LocalPlaytime Clock { get; } = new();
    public Services.GameRuntime Runtime { get; }

    public LibraryViewModel(CatalogService service, SteamLibrary steam, SettingsStore settings, Services.GameRuntime runtime)
    {
        Runtime = runtime;
        Clock.Updated += refresh => { if (refresh) Filter(); };
        this.settings = settings;
        sort = settings.LoadSort();
        this.service = service;
        Steam = steam;
        Steam.Updated += Filter;
        Runtime.Observed += () => Steam.ObserveGames(Runtime);
    }

    private bool polling;
    public async Task PollSteamAsync()
    {
        if (polling || Steam.Scanning) return;
        polling = true;
        try
        {
            await ScanAsync(false);
            if (!Steam.Connected) return;
            await Runtime.RefreshAsync(idleProbe: true);
            await Steam.CheckInstallationsAsync();
        }
        catch (Exception error) { BetaLog.Write("Steam 定期检查失败", error); }
        finally { polling = false; }
    }

    public Task ScanAsync(bool force = true) =>
        catalog == null ? Task.CompletedTask : Steam.ScanAsync(catalog.Games, force);

    public event Action<Game[]>? CatalogLoaded;
    private Catalog? catalog;

    internal IEnumerable<string> ModRoots() => local.Select(copy => copy.Directory)
        .Concat((catalog?.Games ?? []).Select(game => Steam.InstallDirectory(game.Appid)).OfType<string>());
    private LocalInstall[] local = [];
    public IEnumerable<LocalInstall> Copies(uint id) => local.Where(item => item.AppId == id);
    public bool IsFavorite(uint id) => settings.IsFavorite(id);
    public bool ToggleFavorite(uint id) => settings.ToggleFavorite(id);
    public string? CopyName(uint id, string path) => settings.CopyName(id, path);
    public event Action? CopyRenamed;
    public bool RenameCopy(uint id, string path, string name)
    {
        if (!settings.RenameCopy(id, path, name)) return false;
        CopyRenamed?.Invoke();
        return true;
    }
    public string? PreferredSource(uint id) => settings.Source(id);
    public bool SelectSource(uint id, string source) => settings.SaveSource(id, source);

    public async Task<string> ResolveLaunchFileAsync(LocalInstall install)
    {
        var games = catalog?.Games ?? [];
        install = local.FirstOrDefault(c => c.AppId == install.AppId &&
            c.Directory.Equals(install.Directory, StringComparison.OrdinalIgnoreCase)) ?? throw new IOException("本地游戏已移除。");
        var file = await Task.Run(() => LocalGames.LaunchFile(install, games));
        if (!local.Contains(install)) throw new IOException("本地游戏已移除。");
        return file;
    }
    public event Action? ScanLocal;
    public void SetLocalGames(IEnumerable<LocalInstall> installs)
    {
        var copies = installs.OrderBy(g => g.Directory, StringComparer.OrdinalIgnoreCase).ToArray();
        if (local.SequenceEqual(copies)) return;
        local = copies;
        Runtime.SetEntries(copies);
        Filter();
    }
    private LibraryTile[] visible = [];
    private string query = "";
    private int sort;
    private string status = "正在读取游戏目录…";
    private bool busy;
    public bool Busy { get => busy; private set => SetProperty(ref busy, value); }
    public string Status { get => status; private set => SetProperty(ref status, value); }
    public bool Failed => catalog?.Sync.Status == "failed";
    public bool Stale => catalog != null && DateTimeOffset.UtcNow - catalog.Sync.ConfirmedAt > TimeSpan.FromDays(10);
    public LibraryTile[] Visible { get => visible; private set => SetProperty(ref visible, value); }
    public string Query { get => query; set { if (SetProperty(ref query, value)) Filter(); } }
    public int Sort
    {
        get => sort;
        set
        {
            if (!SetProperty(ref sort, value)) return;
            settings.SaveSort(value);
            Filter();
        }
    }

    private LibraryTile Tile(Game game)
    {
        var tile = Steam.Tile(game, Copies(game.Appid).Any());
        var sources = Sources(tile);
        return tile with
        {
            TotalSeconds = sources.Sum(s => s.Seconds ?? 0),
            RecentSeconds = sources.Sum(s => s.Recent ?? 0),
            Latest = sources.Max(s => s.Last)
        };
    }

    public bool IsSteamDirectory(uint id, string directory)
    {
        if (string.Equals(directory, Steam.InstallDirectory(id), StringComparison.OrdinalIgnoreCase)) return true;
        // Steam 尚未同步时，也不要把标准库目录下的副本重复计入本地时间。
        return directory.Contains(@"\steamapps\common\", StringComparison.OrdinalIgnoreCase);
    }

    public List<Services.PlaySource> Sources(LibraryTile tile)
    {
        var id = tile.Game.Appid;
        var sources = Clock.Sources(id).ToList();
        foreach (var copy in Copies(id))
            if (!IsSteamDirectory(id, copy.Directory)
                && !sources.Any(s => string.Equals(copy.Directory, s.Directory, StringComparison.OrdinalIgnoreCase)))
                sources.Add(new(copy.Directory, 0, 0, null));
        sources = Groups.Combine(id, sources, Copies(id).Select(c => c.Directory));
        for (int i = 0; i < sources.Count; i++)
            if (sources[i].Directory is { } path && CopyName(id, path) is { } name)
                sources[i] = sources[i] with { Alias = name };
        if (tile.SteamOwned)
            sources.Insert(0, new(null, tile.Playtime?.Minutes * 60d, tile.Playtime?.Fortnight * 60d, tile.Playtime?.LastPlayed));
        return sources;
    }

    private Dictionary<uint, int>? order;
    private void Filter()
    {
        if (catalog is null) return;
        order = null;
        var key = Game.Normalize(Query);
        if (key.Length == 0)
        {
            Visible = OrderedTiles(catalog.Games).ToArray();
            return;
        }

        Visible = catalog.Games.Select(game => (game, rank: game.SearchRank(key)))
            .Where(hit => hit.rank != Game.Match.None)
            .OrderBy(hit => hit.rank)
            .ThenBy(hit => hit.game.Appid)
            .Select(hit => Tile(hit.game))
            .ToArray();
    }

    // 本地目录跟随游戏库排序，但不受搜索框过滤。
    public Dictionary<uint, int> LocalOrder() => order ??= (string.IsNullOrEmpty(Game.Normalize(Query)) ? Visible : OrderedTiles(catalog?.Games ?? []).ToArray())
        .Select((tile, index) => (tile.Game.Appid, index)).ToDictionary(x => x.Appid, x => x.index);

    private IEnumerable<LibraryTile> OrderedTiles(IEnumerable<Game> games)
    {
        var items = games.Select(g => Tile(g))
            .OrderBy(tile => tile.Game.Release.ComingSoon);
        var ordered = Sort switch
        {
            -1 => items.ThenByDescending(t => t.Section == "未拥有" ? 0 : t.TotalSeconds)
                       .ThenByDescending(t => t.Game.Release.Timestamp),
            1 => items.ThenBy(t => t.Game.Release.Timestamp ?? long.MaxValue),
            2 => items.ThenBy(t => t.Game.Initials).ThenBy(t => t.Game.SortName),
            3 => items.ThenByDescending(t => t.Game.Initials).ThenByDescending(t => t.Game.SortName),
            4 => items.ThenBy(t => t.Game.English, StringComparer.OrdinalIgnoreCase),
            5 => items.ThenByDescending(t => t.Game.English, StringComparer.OrdinalIgnoreCase),
            _ => items.ThenByDescending(t => t.Game.Release.Timestamp)
        };
        return ordered.ThenBy(t => t.Game.Appid);
    }

    public async Task RefreshAsync(CancellationToken token)
    {
        if (Busy) return;
        Busy = true;
        string warning = "";
        try
        {
            var initial = catalog is null;
            if (catalog is null)
            {
                catalog = await Task.Run(() =>
                {
                    var localCatalog = service.Local();
                    foreach (var game in localCatalog.Games)
                    {
                        Clock.Sources(game.Appid);
                        Groups.Warm(game.Appid);
                    }
                    return localCatalog;
                }, token);
                Steam.Restore(catalog.Games);
            }
            CatalogLoaded?.Invoke(catalog.Games);
            ScanLocal?.Invoke();
            if (initial && Visible.Length == 0) Filter();
            await ScanAsync();
            var (remote, cached) = await service.DownloadAsync(catalog, token);
            var changed = remote.UpdatedAt != catalog.UpdatedAt;
            var idsChanged = !remote.Games.Select(g => g.Appid).ToHashSet().SetEquals(catalog.Games.Select(g => g.Appid));
            catalog = changed ? remote : remote with { Games = catalog.Games };
            if (changed) CatalogLoaded?.Invoke(catalog.Games);
            if (idsChanged) await ScanAsync();
            else if (changed) Filter();
            if (!cached) warning = "无法保存目录缓存，当前使用在线数据。";
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or IOException
            or InvalidDataException or JsonException or UnauthorizedAccessException)
        {
            BetaLog.Write(e is HttpRequestException { StatusCode: { } code } ? $"刷新游戏目录失败 HTTP {(int)code}" : "刷新游戏目录失败", e);
            warning = catalog == null ? "无法载入游戏目录。" : "在线目录更新失败，正在使用本地数据。";
        }
        finally
        {
            if (Failed) warning = "Steam 目录采集失败，保留上次成功的游戏数据。" + warning;
            else if (Stale)
                warning = "目录超过十天未确认更新。" + warning;
            Status = warning;
            Busy = false;
        }
    }
}
