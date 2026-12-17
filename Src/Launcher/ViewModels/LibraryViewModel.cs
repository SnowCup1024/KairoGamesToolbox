using CommunityToolkit.Mvvm.ComponentModel;
using KairosoftGameToolbox.Core.Games;
using System.Text.Json;

namespace KairosoftGameToolbox.ViewModels;

public sealed class LibraryViewModel(CatalogService service) : ObservableObject
{
    public event Action<Game[]>? CatalogLoaded;
    private Catalog? catalog;
    private Game[] visible = [];
    private string query = "";
    private int sort;
    private string status = "正在读取游戏目录…";
    private bool busy;
    public bool Busy { get => busy; private set => SetProperty(ref busy, value); }
    public string Status { get => status; private set => SetProperty(ref status, value); }
    public bool Failed => catalog?.Sync.Status == "failed";
    public Game[] Visible { get => visible; private set => SetProperty(ref visible, value); }
    public string Query { get => query; set { if (SetProperty(ref query, value)) Filter(); } }
    public int Sort { get => sort; set { if (SetProperty(ref sort, value)) Filter(); } }

    private void Filter()
    {
        if (catalog is null) return;
        var key = Game.Normalize(Query);
        var items = catalog.Games.Where(game => game.Matches(key))
            .OrderBy(game => game.Release.ComingSoon);
        var ordered = Sort switch
        {
            1 => items.ThenBy(g => g.Release.Timestamp ?? long.MaxValue),
            2 => items.ThenBy(g => g.Initials).ThenBy(g => g.SortName),
            3 => items.ThenByDescending(g => g.Initials).ThenByDescending(g => g.SortName),
            4 => items.ThenBy(g => g.English, StringComparer.OrdinalIgnoreCase),
            5 => items.ThenByDescending(g => g.English, StringComparer.OrdinalIgnoreCase),
            _ => items.ThenByDescending(g => g.Release.Timestamp)
        };
        Visible = ordered.ThenBy(g => g.Appid).ToArray();
    }

    public async Task RefreshAsync(CancellationToken token)
    {
        if (Busy) return;
        Busy = true;
        string warning = "";
        try
        {
            if (catalog is null)
            {
                catalog = await Task.Run(service.Local, token);
                CatalogLoaded?.Invoke(catalog.Games);
                Filter();
            }
            var (remote, cached) = await service.DownloadAsync(catalog, token);
            var changed = remote.UpdatedAt != catalog.UpdatedAt;
            catalog = remote;
            CatalogLoaded?.Invoke(remote.Games);
            if (changed) Filter();
            if (!cached) warning = "无法保存目录缓存，当前使用在线数据。";
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or IOException
            or InvalidDataException or JsonException or UnauthorizedAccessException)
        {
            warning = catalog == null ? "无法载入游戏目录。" : "在线目录更新失败，正在使用本地数据。";
        }
        finally
        {
            if (Failed) warning = "Steam 目录采集失败，保留上次成功的游戏数据。" + warning;
            else if (catalog != null && DateTimeOffset.UtcNow - catalog.Sync.ConfirmedAt > TimeSpan.FromDays(10))
                warning = "目录超过十天未确认更新。" + warning;
            Status = warning;
            Busy = false;
        }
    }
}
