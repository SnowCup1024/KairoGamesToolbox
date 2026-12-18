using KairosoftGameToolbox.Core.Games;
using KairosoftGameToolbox.Services;
using KairosoftGameToolbox.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using System.Collections.ObjectModel;

namespace KairosoftGameToolbox.Views;

public sealed partial class LibraryPage : UserControl
{
    private readonly LibraryViewModel model;
    private readonly CoverService covers;
    private LibraryTile[]? rendered;
    private ContentDialog? details;

    public LibraryPage(LibraryViewModel model, CoverService covers)
    {
        this.model = model;
        this.covers = covers;
        InitializeComponent();
        Search.TextChanged += (_, _) =>
        {
            model.Query = Search.Text;
            Scroller.ChangeView(null, 0, null, true);
        };
        Refresh.Click += async (_, _) => await model.RefreshAsync(default);
        model.PropertyChanged += (_, _) => Render();
        model.CatalogLoaded += covers.UpdateCatalog;
        model.Steam.Updated += () =>
        {
            if (details?.Content is not FrameworkElement { DataContext: Game game } content) return;
            var tile = rendered?.FirstOrDefault(t => t.Game.Appid == game.Appid);
            if (tile == null) details.Hide();
            else ShowStats(content, tile);
        };
        covers.Cleared += () =>
        {
            rendered = null;
            Installed.ItemsSource = Owned.ItemsSource = Games.ItemsSource = null;
        };
        Loaded += FirstLoad;
    }

    private async void FirstLoad(object sender, RoutedEventArgs args)
    {
        Loaded -= FirstLoad;
        await model.RefreshAsync(default);
    }

    public void Render()
    {
        if (!ReferenceEquals(rendered, model.Visible))
        {
            rendered = model.Visible;
            void Section(string label, StackPanel group, ItemsRepeater repeater)
            {
                var rows = rendered.Where(t => t.Section == label).ToArray();
                if (repeater.ItemsSource is ObservableCollection<LibraryTile> current &&
                    current.Count == rows.Length)
                {
                    for (var i = 0; i < rows.Length; i++)
                        if (current[i] != rows[i]) current[i] = rows[i];
                }
                else repeater.ItemsSource = new ObservableCollection<LibraryTile>(rows);
                group.Visibility = rows.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            }
            Section("已安装", InstalledGroup, Installed);
            Section("未安装", OwnedGroup, Owned);
            Section(model.Steam.HasInventory ? "未拥有" : "", GamesGroup, Games);
            GamesHeader.Visibility = model.Steam.HasInventory || InstalledGroup.Visibility == Visibility.Visible
                ? Visibility.Visible : Visibility.Collapsed;
            ((TextBlock)GamesHeader.Children[0]).Text = model.Steam.HasInventory ? "未拥有" : "其他游戏";
            DefaultSort.Text = model.Steam.HasInventory ? "默认排序" : "最新发售";
            ReleaseSort.Visibility = model.Steam.HasInventory ? Visibility.Visible : Visibility.Collapsed;
            if (!model.Steam.HasInventory && model.Sort == 0)
            {
                DefaultSort.IsChecked = true;
                model.Sort = -1;
                return;
            }
            if (model.Sort == -1) SortLabel.Text = model.Steam.HasInventory ? "默认排序" : "最新发售";
        }
        var loading = model.Busy && model.Visible.Length == 0 && string.IsNullOrWhiteSpace(model.Query);
        Progress.IsIndeterminate = loading;
        Progress.Visibility = loading ? Visibility.Visible : Visibility.Collapsed;
        Refresh.IsEnabled = !model.Busy;
        Empty.Visibility = !model.Busy && model.Visible.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        EmptyText.Text = string.IsNullOrWhiteSpace(model.Query) ? model.Status : "没有找到匹配的游戏";
        Warning.Visibility = model.Status.Length > 0 && !model.Busy ? Visibility.Visible : Visibility.Collapsed;
        Warning.Background = new SolidColorBrush(model.Failed ? Microsoft.UI.Colors.Crimson : Microsoft.UI.Colors.DarkGoldenrod);
        WarningMessage.Text = model.Status;
    }

    private void SortClicked(object sender, RoutedEventArgs args)
    {
        var option = (RadioMenuFlyoutItem)sender;
        SortLabel.Text = option.Text;
        model.Sort = int.Parse((string)option.Tag);
        Scroller.ChangeView(null, 0, null, true);
    }

    private void ResizeHeader(object sender, SizeChangedEventArgs args)
    {
        var narrow = args.NewSize.Width < 460;
        Grid.SetRow(Tools, narrow ? 1 : 0);
        Grid.SetColumn(Tools, narrow ? 0 : 1);
        Grid.SetColumnSpan(Tools, narrow ? 2 : 1);
        Tools.Width = Math.Clamp(args.NewSize.Width - (narrow ? 0 : 140), 0, Tools.MaxWidth);
        Tools.Margin = new Thickness(0, narrow ? 12 : 0, 0, 0);
    }

    private void ResizeViewport(object sender, SizeChangedEventArgs args)
    {
        if (args.NewSize.Height == args.PreviousSize.Height) return;
        foreach (var grid in new[] { Installed, Owned, Games })
            if (grid != null) ArrangeTiles(grid, grid.ActualWidth, args.NewSize.Height);
    }

    private void ResizeGrid(object sender, SizeChangedEventArgs args)
    {
        if (args.NewSize.Width != args.PreviousSize.Width)
            ArrangeTiles((ItemsRepeater)sender, args.NewSize.Width, Scroller.ActualHeight);
    }

    private static void ArrangeTiles(ItemsRepeater grid, double width, double height)
    {
        if (width <= 0) return;
        var tiles = (UniformGridLayout)grid.Layout;
        var gap = width < 850 ? 12 : 16;
        tiles.MinColumnSpacing = gap;
        tiles.MinRowSpacing = gap + 4;
        var target = Math.Clamp(145 * Math.Sqrt(width / 760), 126, 280);
        var columns = Math.Max(1, (int)Math.Round((width + gap) / (target + gap)));
        // 给分区标题留出高度，短窗口优先完整展示第一行，同时保证文字可读。
        var maxWidth = Math.Max(128, (height - 44) / 1.5);
        var fit = (int)Math.Ceiling((width + gap) / (maxWidth + gap));
        var limit = Math.Max(1, (int)((width + gap) / (128 + gap)));
        columns = Math.Clamp(Math.Max(columns, fit), 1, limit);
        var tile = (width + gap) / columns - gap;
        tiles.MaximumRowsOrColumns = columns;
        // 为 WinUI 按列计算间距及像素取整留余量，剩余宽度由 Fill 均分。
        tiles.MinItemWidth = Math.Max(1, Math.Floor(width / columns) - gap - 1);
        tiles.MinItemHeight = Math.Round(tile * 1.5);
    }

    private void CaptionLoaded(object sender, RoutedEventArgs args) => FormatCaption((StackPanel)sender);

    private void CaptionChanged(FrameworkElement sender, DataContextChangedEventArgs args)
    {
        if (sender.IsLoaded) FormatCaption((StackPanel)sender);
    }

    private void FitCaption(object sender, SizeChangedEventArgs args)
    {
        if (args.NewSize.Width != args.PreviousSize.Width) FormatCaption((StackPanel)sender);
    }

    private static void FormatCaption(StackPanel panel)
    {
        if (panel.DataContext is not LibraryTile tile) return;
        var compact = panel.ActualWidth < 176;
        panel.Padding = compact ? new Thickness(6, 34, 6, 6) : new Thickness(9, 52, 9, 10);
        panel.Spacing = compact ? 2 : 3;
        ((TextBlock)panel.Children[0]).FontSize = compact ? 14 : 16;
        var subtitle = (TextBlock)panel.Children[1];
        subtitle.FontSize = compact ? 11 : Math.Clamp((panel.ActualWidth - 18) / 14, 11, 12.5);
        subtitle.LineHeight = compact ? 15 : 18;
        subtitle.Text = tile.Subtitle(compact);
        var row = (Viewbox)panel.Children[2];
        var badges = ((StackPanel)row.Child).Children;
        badges[0].Visibility = tile.SteamOwned ? Visibility.Visible : Visibility.Collapsed;
        badges[1].Visibility = tile.Local ? Visibility.Visible : Visibility.Collapsed;
        badges[2].Visibility = tile.Game.Release.ComingSoon ? Visibility.Visible : Visibility.Collapsed;
        row.Visibility = tile.SteamOwned || tile.Local || tile.Game.Release.ComingSoon ? Visibility.Visible : Visibility.Collapsed;
    }

    private void CoverLoaded(object sender, RoutedEventArgs args) => LoadCover((Image)sender);

    private void CoverChanged(FrameworkElement sender, DataContextChangedEventArgs args)
    {
        var image = (Image)sender;
        if (image.IsLoaded) LoadCover(image);
    }

    private async void LoadCover(Image image)
    {
        var source = image.DataContext;
        var game = (source as LibraryTile)?.Game ?? source as Game;
        if (game == null) return;
        var tone = source is LibraryTile tile ? tile.Tone : CoverTone.Original;
        var key = (game.CoverUrl, tone);
        var request = covers.GetAsync(game, tone);
        if (!request.IsCompleted && !Equals(image.Tag, key)) image.Source = null;
        var cover = await request;
        if (!ReferenceEquals(image.DataContext, source)) return;
        image.Tag = key;
        if (!ReferenceEquals(image.Source, cover)) image.Source = cover;
    }

    private static void ShowStats(FrameworkElement content, LibraryTile tile)
    {
        var stats = (Grid)content.FindName("Stats");
        stats.DataContext = tile;
        stats.Visibility = tile.ShowPlaytime ? Visibility.Visible : Visibility.Collapsed;
    }

    private async void ShowDetails(object sender, RoutedEventArgs args)
    {
        if (sender is not Button { DataContext: LibraryTile tile }) return;
        var game = tile.Game;
        var content = (FrameworkElement)((DataTemplate)Resources["GameDetails"]).LoadContent();
        content.DataContext = game;
        ShowStats(content, tile);
        ((HyperlinkButton)content.FindName("Store")).NavigateUri =
            new Uri($"https://store.steampowered.com/app/{game.Appid}/");
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot, RequestedTheme = ActualTheme, Title = game.Title,
            CloseButtonText = "关闭", Content = content
        };
        details = dialog;
        try { await dialog.ShowAsync(); }
        finally { details = null; }
    }
}
