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

    public LibraryPage(LibraryViewModel model, CoverService covers)
    {
        this.model = model;
        this.covers = covers;
        InitializeComponent();
        Search.TextChanged += (_, _) => model.Query = Search.Text;
        Refresh.Click += async (_, _) => await model.RefreshAsync(default);
        model.PropertyChanged += (_, _) => Render();
        model.CatalogLoaded += covers.UpdateCatalog;
        covers.Cleared += () => Games.ItemsSource = null;
        Loaded += FirstLoad;
    }

    private async void FirstLoad(object sender, RoutedEventArgs args)
    {
        Loaded -= FirstLoad;
        await model.RefreshAsync(default);
    }

    public void Render()
    {
        if (!ReferenceEquals(Games.ItemsSource, model.Visible))
        {
            Games.ItemsSource = model.Visible;
            Scroller.ChangeView(null, 0, null, true);
        }
        Progress.IsIndeterminate = model.Busy;
        Progress.Visibility = model.Busy ? Visibility.Visible : Visibility.Collapsed;
        Refresh.IsEnabled = !model.Busy;
        Empty.Visibility = !model.Busy && model.Visible.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        EmptyText.Text = string.IsNullOrWhiteSpace(model.Query) ? model.Status : "没有找到匹配的游戏";
        Warning.Visibility = model.Status.Length > 0 && !model.Busy ? Visibility.Visible : Visibility.Collapsed;
        Warning.Background = new SolidColorBrush(model.Failed ? Microsoft.UI.Colors.Crimson : Microsoft.UI.Colors.DarkGoldenrod);
        ToolTipService.SetToolTip(Warning, model.Status);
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
        var gap = Tiles.MinColumnSpacing;
        // 大窗口同时增加列数和封面尺寸，小窗口保留约五列。
        var target = Math.Clamp(145 * Math.Sqrt(width / 760), 126, 280);
        var columns = Math.Max(1, (int)Math.Round((width + gap) / (target + gap)));
        // 用网格实宽决定列数。给 WinUI 的布局取整留余量，再让 Fill 均分剩余宽度。
        var tile = (width + gap) / columns - gap;
        Tiles.MaximumRowsOrColumns = columns;
        Tiles.MinItemWidth = Math.Max(1, Math.Floor(width / columns) - gap - 1);
        Tiles.MinItemHeight = Math.Round(tile * 1.5) + 60;
    }

    private void BadgeChanged(FrameworkElement sender, DataContextChangedEventArgs args) =>
        sender.Visibility = args.NewValue is Game { Release.ComingSoon: true } ? Visibility.Visible : Visibility.Collapsed;

    private void CoverLoaded(object sender, RoutedEventArgs args) => LoadCover((Image)sender);

    private void CoverChanged(FrameworkElement sender, DataContextChangedEventArgs args)
    {
        var image = (Image)sender;
        if (image.IsLoaded) LoadCover(image);
    }

    private async void LoadCover(Image image)
    {
        if (image.DataContext is not Game game) return;
        var request = covers.GetAsync(game);
        if (!request.IsCompleted && !Equals(image.Tag, game.CoverUrl)) image.Source = null;
        var cover = await request;
        if (!ReferenceEquals(image.DataContext, game)) return;
        image.Tag = game.CoverUrl;
        if (!ReferenceEquals(image.Source, cover)) image.Source = cover;
    }

    private async void ShowDetails(object sender, RoutedEventArgs args)
    {
        if (sender is not Button { DataContext: Game game }) return;
        var content = (FrameworkElement)((DataTemplate)Resources["GameDetails"]).LoadContent();
        content.DataContext = game;
        ((HyperlinkButton)content.FindName("Store")).NavigateUri =
            new Uri($"https://store.steampowered.com/app/{game.Appid}/");
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot, RequestedTheme = ActualTheme, Title = game.Title,
            CloseButtonText = "关闭", Content = content
        };
        await dialog.ShowAsync();
    }
}
