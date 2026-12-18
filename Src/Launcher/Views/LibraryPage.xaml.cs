using KairosoftGameToolbox.Core.Games;
using KairosoftGameToolbox.Services;
using KairosoftGameToolbox.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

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
        Search.TextChanged += (_, _) => model.Query = Search.Text;
        Refresh.Click += async (_, _) => await model.RefreshAsync(default);
        model.PropertyChanged += (_, _) => Render();
        model.CatalogLoaded += covers.UpdateCatalog;
        model.Steam.Updated += () => details?.Hide();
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
                repeater.ItemsSource = rows;
                group.Visibility = rows.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            }
            Section("已安装", InstalledGroup, Installed);
            Section("未安装", OwnedGroup, Owned);
            Section(model.Steam.Connected ? "未拥有" : "", GamesGroup, Games);
            GamesHeader.Visibility = model.Steam.Connected || InstalledGroup.Visibility == Visibility.Visible
                ? Visibility.Visible : Visibility.Collapsed;
            ((TextBlock)GamesHeader.Children[0]).Text = model.Steam.Connected ? "未拥有" : "其他游戏";
            DefaultSort.Text = model.Steam.Connected ? "默认排序" : "最新发售";
            ReleaseSort.Visibility = model.Steam.Connected ? Visibility.Visible : Visibility.Collapsed;
            if (!model.Steam.Connected && model.Sort == 0)
            {
                DefaultSort.IsChecked = true;
                model.Sort = -1;
                return;
            }
            if (model.Sort == -1) SortLabel.Text = model.Steam.Connected ? "默认排序" : "最新发售";
            Scroller.ChangeView(null, 0, null, true);
        }
        Progress.IsIndeterminate = model.Busy;
        Progress.Visibility = model.Busy ? Visibility.Visible : Visibility.Collapsed;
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

    private void ResizeGrid(object sender, SizeChangedEventArgs args)
    {
        var width = args.NewSize.Width;
        if (width <= 0 || width == args.PreviousSize.Width) return;
        var tiles = (UniformGridLayout)((ItemsRepeater)sender).Layout;
        var gap = tiles.MinColumnSpacing;
        // 大窗口同时增加列数和封面尺寸，小窗口保留约五列。
        var target = Math.Clamp(145 * Math.Sqrt(width / 760), 126, 280);
        var columns = Math.Max(1, (int)Math.Round((width + gap) / (target + gap)));
        // 为最长的中文运行日期保留一行，避免各卡片分别缩小字号。
        if (!ReferenceEquals(sender, Games))
            columns = Math.Min(columns, Math.Max(1, (int)((width + gap) / (176 + gap))));
        // 用网格实宽决定列数。给 WinUI 的布局取整留余量，再让 Fill 均分剩余宽度。
        var tile = (width + gap) / columns - gap;
        tiles.MaximumRowsOrColumns = columns;
        tiles.MinItemWidth = Math.Max(1, Math.Floor(width / columns) - gap - 1);
        tiles.MinItemHeight = Math.Round(tile * 1.5);
    }

    private void FitCaption(object sender, SizeChangedEventArgs args)
    {
        // 用整列的可用宽度选择字号，短句和长句保持一致。
        if (args.NewSize.Width == args.PreviousSize.Width) return;
        ((TextBlock)sender).FontSize = Math.Clamp(args.NewSize.Width / 14, 11, 12.5);
    }

    private void BadgeChanged(FrameworkElement sender, DataContextChangedEventArgs args)
    {
        var badges = ((StackPanel)sender).Children;
        if (badges.Count != 3) return;
        var tile = args.NewValue as LibraryTile;
        badges[0].Visibility = tile?.Game.Release.ComingSoon == true ? Visibility.Visible : Visibility.Collapsed;
        badges[1].Visibility = tile?.SteamOwned == true ? Visibility.Visible : Visibility.Collapsed;
        badges[2].Visibility = tile?.Local == true ? Visibility.Visible : Visibility.Collapsed;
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

    private async void ShowDetails(object sender, RoutedEventArgs args)
    {
        if (sender is not Button { DataContext: LibraryTile tile }) return;
        var game = tile.Game;
        var content = (FrameworkElement)((DataTemplate)Resources["GameDetails"]).LoadContent();
        content.DataContext = game;
        if (tile.ShowPlaytime)
        {
            var stats = (Grid)content.FindName("Stats");
            stats.DataContext = tile;
            stats.Visibility = Visibility.Visible;
        }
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
