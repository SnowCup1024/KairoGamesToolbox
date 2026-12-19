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

    public Services.GameRuntime Runtime { get; }

    public LibraryViewModel(CatalogService service, SteamLibrary steam, SettingsStore settings, Services.GameRuntime runtime)
    {
        Runtime = runtime;
        this.settings = settings;
        sort = settings.LoadSort();
        this.service = service;
        Steam = steam;
        Steam.Updated += Filter;
    }

    public Task ScanAsync(bool force = true) =>
        catalog == null ? Task.CompletedTask : Steam.ScanAsync(catalog.Games, force);

    public event Action<Game[]>? CatalogLoaded;
    private Catalog? catalog;
    private LocalInstall[] local = [];
    public IEnumerable<LocalInstall> Copies(uint id) => local.Where(item => item.AppId == id);
    public string? PreferredSource(uint id) => settings.Source(id);
    public bool SelectSource(uint id, string source) => settings.SaveSource(id, source);

    public async Task<string> ResolveLaunchFileAsync(LocalInstall install)
    {
        var games = catalog?.Games ?? [];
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

    private void Filter()
    {
        if (catalog is null) return;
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
            .Select(hit => Steam.Tile(hit.game, Copies(hit.game.Appid).Any()))
            .ToArray();
    }

    // 本地目录跟随游戏库排序，但不受搜索框过滤。
    public Dictionary<uint, int> LocalOrder() => OrderedTiles(catalog?.Games ?? [])
        .Select((tile, index) => (tile.Game.Appid, index)).ToDictionary(x => x.Appid, x => x.index);

    private IEnumerable<LibraryTile> OrderedTiles(IEnumerable<Game> games)
    {
        var items = games.Select(g => Steam.Tile(g, Copies(g.Appid).Any()))
            .OrderBy(tile => tile.Game.Release.ComingSoon);
        var ordered = Sort switch
        {
            -1 => items.ThenByDescending(t => Math.Max(0, t.Playtime?.Minutes ?? 0))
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
                catalog = await Task.Run(service.Local, token);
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
            BetaLog.Write("刷新游戏目录失败", e);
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
