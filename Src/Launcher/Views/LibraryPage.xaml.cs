using KairosoftGameToolbox.Services;
using KairosoftGameToolbox.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Hosting;

namespace KairosoftGameToolbox.Views;

public sealed partial class LibraryPage : UserControl
{
    private readonly LibraryViewModel model;
    private readonly GameActions actions;
    private readonly CoverService covers;
    private LibraryTile[]? rendered;
    private GameDetailsPage? details;
    private System.Numerics.Vector2 anchor;
    private float compactScale;

    public event Action<string>? SyncWarning;

    public LibraryPage(LibraryViewModel model, CoverService covers)
    {
        this.model = model;
        actions = new(model, message => SyncWarning?.Invoke(message));
        this.covers = covers;
        InitializeComponent();
        Motion.Feedback(Refresh);
        var selected = SortMenu.Items.OfType<RadioMenuFlyoutItem>()
            .First(item => int.Parse((string)item.Tag, System.Globalization.CultureInfo.InvariantCulture) == model.Sort);
        selected.IsChecked = true;
        SortLabel.Text = selected.Text;
        Search.TextChanged += (_, _) =>
        {
            model.Query = Search.Text;
            Scroller.ChangeView(null, 0, null, true);
        };
        Refresh.Click += async (_, _) => await model.RefreshAsync(default);
        model.PropertyChanged += (_, args) =>
        {
            Render();
            if (args.PropertyName == nameof(model.Busy) && !model.Busy && model.Status.Length > 0)
                SyncWarning?.Invoke(model.Status);
        };
        model.CatalogLoaded += covers.UpdateCatalog;
        Loaded += FirstLoad;
    }

    private async void FirstLoad(object sender, RoutedEventArgs args)
    {
        Loaded -= FirstLoad;
        Motion.Enter(this, 22, 500, .32f, .972f);
        await model.RefreshAsync(default);
    }

    private bool filtering;
    private bool hasResults;

    private void ClearFilters(object sender, RoutedEventArgs args)
    {
        SteamFilter.IsChecked = LocalFilter.IsChecked = NewFilter.IsChecked = false;
        FilterChanged(sender, args);
    }

    private void FilterChanged(object sender, RoutedEventArgs args)
    {
        int count = new[] { SteamFilter, LocalFilter, NewFilter }.Count(box => box.IsChecked == true);
        filtering = count > 0;
        FilterLabel.Text = filtering ? $"筛选 {count}" : "筛选";
        rendered = null;
        Render();
        Motion.Enter(Scroller, 14, 395, .4f, .98f);
        Scroller.ChangeView(null, 0, null, true);
    }

    private bool Matches(LibraryTile tile)
    {
        var steam = SteamFilter.IsChecked == true;
        var local = LocalFilter.IsChecked == true;
        return (!steam && !local || steam && tile.SteamOwned || local && tile.Local) &&
            (NewFilter.IsChecked != true || tile.TotalSeconds <= 0 && tile.RecentSeconds <= 0 && tile.Latest == null);
    }

    public void Render()
    {
        if (!ReferenceEquals(rendered, model.Visible))
        {
            rendered = model.Visible;
            if (details?.DataContext is LibraryTile selected)
            {
                var updated = rendered.FirstOrDefault(t => t.Game.Appid == selected.Game.Appid);
                if (updated == null) ReturnToLibrary();
                else details.Display(updated);
            }

            var results = filtering ? rendered.Where(Matches).ToArray() : rendered;
            hasResults = results.Length > 0;
            UpdateBoard(results);
        }
        var loading = model.Busy && model.Visible.Length == 0 && string.IsNullOrWhiteSpace(model.Query);
        Progress.IsIndeterminate = loading;
        Progress.Visibility = loading ? Visibility.Visible : Visibility.Collapsed;
        Refresh.IsEnabled = !model.Busy;
        Empty.Visibility = !model.Busy && !hasResults ? Visibility.Visible : Visibility.Collapsed;
        EmptyText.Text = filtering ? "没有符合筛选条件的游戏" : string.IsNullOrWhiteSpace(model.Query) ? model.Status : "没有找到匹配的游戏";
        Warning.Visibility = !model.Busy && (model.Failed || model.Stale) && model.Status.Length > 0
            ? Visibility.Visible : Visibility.Collapsed;
        WarningBadge.Background = new SolidColorBrush(model.Failed ? Microsoft.UI.Colors.Crimson : Microsoft.UI.Colors.DarkGoldenrod);
        WarningMessage.Text = model.Status;
    }

    private void SortClicked(object sender, RoutedEventArgs args)
    {
        var option = (RadioMenuFlyoutItem)sender;
        SortLabel.Text = option.Text;
        model.Sort = int.Parse((string)option.Tag, System.Globalization.CultureInfo.InvariantCulture);
        Scroller.ChangeView(null, 0, null, true);
        Motion.Enter(Scroller, 14, 395, .4f, .98f);
    }

    private void ResizeHeader(object sender, SizeChangedEventArgs args)
    {
        var narrow = args.NewSize.Width < 560;
        Grid.SetRow(Tools, narrow ? 1 : 0);
        Grid.SetColumn(Tools, narrow ? 0 : 1);
        Grid.SetColumnSpan(Tools, narrow ? 2 : 1);
        Tools.Width = Math.Clamp(args.NewSize.Width - (narrow ? 0 : 140), 0, Tools.MaxWidth);
        Tools.Margin = new Thickness(0, narrow ? 12 : 0, 0, 0);
    }

    private readonly Dictionary<uint, Grid> cards = [];
    private readonly List<(Grid Header, Grid[] Items)> sections = [];
    private Microsoft.UI.Composition.ImplicitAnimationCollection? movement;

    private void UpdateBoard(LibraryTile[] results)
    {
        var ids = results.Select(t => t.Game.Appid).ToHashSet();
        foreach (var id in cards.Keys.Where(id => !ids.Contains(id)).ToArray())
        {
            Board.Children.Remove(cards[id]);
            cards.Remove(id);
        }

        sections.Clear();
        var index = 0;
        void Section(string label, Grid header)
        {
            var items = new List<Grid>();
            foreach (var tile in results)
            {
                var id = tile.Game.Appid;
                var section = model.IsFavorite(id) ? "我的收藏" : tile.Game.Release.ComingSoon ? "即将推出" : tile.Section;
                if (section != label) continue;
                if (!cards.TryGetValue(id, out var card))
                {
                    card = (Grid)((DataTemplate)Resources["Tile"]).LoadContent();
                    cards.Add(id, card);
                    card.DataContext = tile;
                    Board.Children.Add(card);
                }
                else if (card.DataContext as LibraryTile != tile) card.DataContext = tile;
                Canvas.SetZIndex(card, card.Tag is Grid previous && previous != header ? 2 : 1);
                card.Tag = header;
                ((Button)card.Children[0]).TabIndex = index++;
                LoadCover(card);
                items.Add(card);
            }
            header.Visibility = items.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            if (items.Count > 0) sections.Add((header, items.ToArray()));
        }
        Section("我的收藏", FavoritesHeader);
        Section("已安装", InstalledHeader);
        Section("未安装", OwnedHeader);
        Section(model.Steam.HasInventory ? "未拥有" : "", GamesHeader);
        Section("即将推出", UpcomingHeader);
        if (!model.Steam.HasInventory && sections.Count == 1) GamesHeader.Visibility = Visibility.Collapsed;
        ((TextBlock)GamesHeader.Children[0]).Text = model.Steam.HasInventory ? "未拥有" : "其他游戏";
        RefreshQuick();
        ArrangeTiles(true);
    }

    private void ResizeViewport(object sender, SizeChangedEventArgs args) => ArrangeTiles(false);

    private void ArrangeTiles(bool animate)
    {
        var width = Scroller.ActualWidth - 16;
        var height = Scroller.ActualHeight;
        if (width <= 0) return;
        var gap = width < 850 ? 12 : 16;
        Board.ColumnSpacing = gap;
        var target = Math.Clamp(145 * Math.Sqrt(width / 760), 126, 280);
        var columns = Math.Max(1, (int)Math.Round((width + gap) / (target + gap)));
        // 给分区标题留出高度，短窗口优先完整展示第一行，同时保证文字可读。
        var maxWidth = Math.Max(128, (height - 44) / 1.5);
        var fit = (int)Math.Ceiling((width + gap) / (maxWidth + gap));
        var limit = Math.Max(1, (int)((width + gap) / (128 + gap)));
        columns = Math.Clamp(Math.Max(columns, fit), 1, limit);
        var tile = (width + gap) / columns - gap;
        while (Board.ColumnDefinitions.Count > columns) Board.ColumnDefinitions.RemoveAt(columns);
        while (Board.ColumnDefinitions.Count < columns) Board.ColumnDefinitions.Add(new ColumnDefinition());
        var row = 0;
        void Row(GridLength size)
        {
            if (row == Board.RowDefinitions.Count) Board.RowDefinitions.Add(new RowDefinition());
            Board.RowDefinitions[row++].Height = size;
        }

        // 保持卡片在同一视觉树中，合成器可从当前偏移连续移动到新的布局位置。
        foreach (var (header, items) in sections)
        {
            if (row > 0) Row(new GridLength(24));
            if (header.Visibility == Visibility.Visible)
            {
                Grid.SetRow(header, row);
                Grid.SetColumnSpan(header, columns);
                Row(GridLength.Auto);
                Row(new GridLength(12));
            }
            for (var i = 0; i < items.Length; i++)
            {
                if (i % columns == 0)
                {
                    if (i > 0) Row(new GridLength(gap + 4));
                    Row(new GridLength(Math.Round(tile * 1.5)));
                }
                var card = items[i];
                ElementCompositionPreview.GetElementVisual(card).ImplicitAnimations =
                    animate && Motion.Enabled && card.IsLoaded && card.ActualWidth > 0 && details == null
                        ? (movement ??= Motion.CardMovement(Board)) : null;
                Grid.SetRow(card, row - 1);
                Grid.SetColumn(card, i % columns);
            }
        }
        while (Board.RowDefinitions.Count > row) Board.RowDefinitions.RemoveAt(row);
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

    private static Grid Layers(Grid card) => (Grid)card.FindName("CoverLayers");

    internal void SuspendImages()
    {
        foreach (var card in cards.Values)
        {
            var surface = Layers(card);
            surface.Tag = null;
            foreach (Image layer in surface.Children) layer.Source = null;
        }
        details?.SuspendImages();
    }

    internal void ResumeImages()
    {
        foreach (var card in cards.Values) LoadCover(card);
        if (details?.DataContext is LibraryTile tile) details.Display(tile, true);
    }

    private sealed record CoverRequest(string? Url, CoverTone Tone);

    private async void LoadCover(Grid card)
    {
        if (covers.Suspended || card.DataContext is not LibraryTile tile) return;
        var surface = Layers(card);
        var key = new CoverRequest(tile.Game.CoverUrl, tile.Tone);
        if (Equals(surface.Tag, key)) return;
        surface.Tag = key;
        // 同游戏的统计刷新可以替换 tile。只在图片请求被替代或释放后丢弃结果。
        var primary = (Image)surface.Children[0];
        var overlay = (Image)surface.Children[1];
        var request = covers.GetAsync(tile.Game, tile.Tone);
        var fade = primary.Source == null && !request.IsCompleted;
        var cover = await request;
        if (covers.Suspended || !ReferenceEquals(surface.Tag, key)) return;
        if (cover == null)
        {
            surface.Tag = null;
            return;
        }
        primary.Source = cover;
        overlay.Source = null;
        if (fade) Motion.Enter(surface, 0, 370, 0);
        if (tile.Tone != CoverTone.Muted) return;
        var color = await covers.GetAsync(tile.Game);
        if (!covers.Suspended && ReferenceEquals(surface.Tag, key)) overlay.Source = color;
    }

    private void TileLoaded(object sender, RoutedEventArgs args)
    {
        var tile = (Button)sender;
        tile.Loaded -= TileLoaded;
        Motion.Feedback(tile, hover: 1.045f);
    }

    private async void PrepareDetails(object sender, Microsoft.UI.Xaml.Input.PointerRoutedEventArgs args)
    {
        if (sender is not Button { DataContext: LibraryTile tile } button) return;
        if (details == null) await covers.WarmDetailsAsync(tile.Game);
    }

    private Source? QuickAction(LibraryTile tile)
    {
        if (tile.Game.Release.ComingSoon || tile.Section is not ("已安装" or "未安装"))
            return new("Steam 商店", null, Operation.Store);
        if (tile.Section == "未安装") return new("Steam 版", null, Operation.Install);
        return actions.Preferred(tile.Game.Appid, actions.Options(tile).FindAll(s => s.Action == Operation.Play));
    }

    private Grid? hovered;

    private void RefreshQuick()
    {
        if (hovered is { } grid) SetQuick(grid, true);
    }

    private void TileChanged(FrameworkElement sender, DataContextChangedEventArgs args)
    {
        if (sender is Grid { Children.Count: 3 } grid) SetQuick(grid, hovered == grid);
    }

    private void RevealQuick(object sender, Microsoft.UI.Xaml.Input.PointerRoutedEventArgs args)
    {
        if (hovered == null) model.Runtime.Changed += RefreshQuick;
        hovered = (Grid)sender;
        RefreshQuick();
    }

    private void HideQuick(object sender, Microsoft.UI.Xaml.Input.PointerRoutedEventArgs args) =>
        TileUnloaded(sender, args);

    private void TileUnloaded(object sender, RoutedEventArgs args)
    {
        if (!ReferenceEquals(sender, hovered)) return;
        model.Runtime.Changed -= RefreshQuick;
        hovered = null;
        covers.CancelWarmup();
        SetQuick((Grid)sender, false);
    }

    private void SetQuick(Grid grid, bool visible)
    {
        var button = (Button)grid.Children[1];
        var star = (Button)grid.Children[2];
        if (!visible || grid.DataContext is not LibraryTile tile)
        {
            star.Visibility = button.Visibility = Visibility.Collapsed;
            return;
        }
        var saved = model.IsFavorite(tile.Game.Appid);
        var icon = (FontIcon)((Border)star.Content).Child;
        icon.Glyph = saved ? "\uE735" : "\uE734";
        icon.Foreground = new SolidColorBrush(saved ? Microsoft.UI.Colors.Gold : Microsoft.UI.Colors.White);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(star, saved ? "取消收藏" : "收藏游戏");
        var source = QuickAction(tile);
        var (glyph, label) = source?.Action switch
        {
            Operation.Store => ("\uE8A7", "在 Steam 商店查看"),
            Operation.Install => ("\uE896", "安装游戏"),
            _ => ("\uE768", "启动游戏")
        };
        ((FontIcon)((Border)button.Content).Child).Glyph = glyph;
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(button, label);
        button.IsEnabled = source != null && (source.Action != Operation.Play ||
            source.Path is { } path && model.Runtime.Status(path) == null);
        if (button.Visibility == Visibility.Visible) return;
        star.Visibility = button.Visibility = Visibility.Visible;
        Motion.Enter(star, -8, 350, 0, .76f);
        Motion.Enter(button, -6, 305, 0, .8f);
    }

    private void FavoriteClick(object sender, RoutedEventArgs args)
    {
        if (sender is not Button { DataContext: LibraryTile tile }) return;
        if (!model.ToggleFavorite(tile.Game.Appid))
        {
            SyncWarning?.Invoke("无法保存收藏，请检查设置目录。");
            return;
        }
        rendered = null;
        Render();
    }

    private async void QuickClick(object sender, RoutedEventArgs args)
    {
        if (sender is not Button { DataContext: LibraryTile tile } button || QuickAction(tile) is not { } source) return;
        var id = tile.Game.Appid;
        await actions.ExecuteAsync(id, source, () => button.IsLoaded &&
            button.DataContext is LibraryTile current && current.Game.Appid == id && QuickAction(current) == source);
    }

    private void ShowLaunchMenu(Button card, Microsoft.UI.Xaml.Input.ContextRequestedEventArgs args,
        uint id, List<Source> versions, Func<bool> current)
    {
        var panel = new StackPanel { Spacing = 1, MinWidth = 164, MaxWidth = 202 };
        var flyout = new Flyout { Content = panel, FlyoutPresenterStyle = (Style)Resources["CompactMenu"] };
        Button Command(string label, string glyph, Action click)
        {
            var line = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
            line.Children.Add(new FontIcon { Glyph = glyph, FontSize = 16 });
            line.Children.Add(new TextBlock { Text = label });
            var button = new Button
            {
                Content = line, Padding = new Thickness(9, 5, 9, 5), CornerRadius = new(7), HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Style = (Style)Application.Current.Resources["SubtleButtonStyle"]
            };
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(button, label);
            button.Click += (_, _) =>
            {
                flyout.Hide();
                if (current()) click();
            };
            panel.Children.Add(button);
            return button;
        }

        var choice = actions.Preferred(id, versions);
        var play = Command("启动游戏", "\uE768", async () =>
        {
            if (choice is { } source) await actions.ExecuteAsync(id, source, current);
        });
        var folder = Command("打开游戏目录", "\uE8B7", async () =>
        {
            if (choice?.Path is { } path) await actions.OpenFolderAsync(path);
        });
        var picker = new ComboBox
        {
            PlaceholderText = "选择游戏版本", CornerRadius = new(8), HorizontalAlignment = HorizontalAlignment.Stretch,
            Margin = new Thickness(4, 3, 4, 4), IsEnabled = versions.Count > 1
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(picker, "游戏版本");
        foreach (var version in versions)
        {
            var item = new ComboBoxItem { Content = version.Name, CornerRadius = new(6) };
            if (version.Local) ToolTipService.SetToolTip(item, version.Path);
            picker.Items.Add(item);
            if (version == choice) picker.SelectedItem = item;
        }
        void Update()
        {
            play.IsEnabled = choice?.Path is { } path && model.Runtime.Status(path) == null;
            folder.IsEnabled = choice?.Path != null;
        }
        picker.SelectionChanged += (_, _) =>
        {
            if (!current() || picker.SelectedIndex < 0) return;
            choice = versions[picker.SelectedIndex];
            if (!model.SelectSource(id, choice.Key))
                SyncWarning?.Invoke("已切换游戏版本，但无法保存选择。");
            Update();
            RefreshQuick();
        };
        panel.Children.Add(picker);
        Command("查看游戏详情", "\uE946", () => OpenDetails(card));
        Command("在 Steam 商店查看", "\uE8A7", async () => await actions.OpenStoreAsync(id));
        Update();
        flyout.Opened += (_, _) => model.Runtime.Changed += Update;
        flyout.Closed += (_, _) => model.Runtime.Changed -= Update;
        if (args.TryGetPosition(card, out var point))
            flyout.ShowAt(card, new Microsoft.UI.Xaml.Controls.Primitives.FlyoutShowOptions { Position = point });
        else flyout.ShowAt(card);
    }

    private void CardMenu(UIElement sender, Microsoft.UI.Xaml.Input.ContextRequestedEventArgs args)
    {
        if (sender is not Grid grid || grid.Children[0] is not Button { DataContext: LibraryTile tile } card) return;
        args.Handled = true;
        var id = tile.Game.Appid;
        var menu = new MenuFlyout();
        bool Current() => card.IsLoaded && card.DataContext is LibraryTile active && active.Game.Appid == id;
        MenuFlyoutItem Add(string text, string glyph, Action click)
        {
            var item = new MenuFlyoutItem { Text = text, Icon = new FontIcon { Glyph = glyph } };
            item.Click += (_, _) => { if (Current()) click(); };
            menu.Items.Add(item);
            return item;
        }

        var versions = actions.Options(tile).FindAll(s => s.Action == Operation.Play);
        if (tile.Section == "已安装" && !tile.Game.Release.ComingSoon)
        {
            ShowLaunchMenu(card, args, id, versions, Current);
            return;
        }
        else if (tile.Section == "未安装" && !tile.Game.Release.ComingSoon)
        {
            Add("安装游戏", "\uE896", async () => await actions.ExecuteAsync(id, new("Steam 版", null, Operation.Install), Current));
            menu.Items.Add(new MenuFlyoutSeparator());
        }
        Add("查看游戏详情", "\uE946", () => OpenDetails(card));
        Add("在 Steam 商店查看", "\uE8A7", async () => await actions.OpenStoreAsync(id));
        if (args.TryGetPosition(card, out var point)) menu.ShowAt(card, point);
        else menu.ShowAt(card);
    }

    private void ShowDetails(object sender, RoutedEventArgs args) => OpenDetails(sender);

    private void OpenDetails(object sender)
    {
        if (sender is not Button { DataContext: LibraryTile tile } button || details != null) return;
        covers.CancelWarmup();
        var point = button.TransformToVisual(DetailsHost).TransformPoint(new(button.ActualWidth / 2, button.ActualHeight / 2));
        var width = Math.Max(1, DetailsHost.ActualWidth);
        var height = Math.Max(1, DetailsHost.ActualHeight);
        anchor = new((float)Math.Clamp(point.X / width, 0, 1), (float)Math.Clamp(point.Y / height, 0, 1));
        compactScale = (float)Math.Clamp(Math.Sqrt(button.ActualWidth * button.ActualHeight / (width * height)), .22, .42);
        var page = new GameDetailsPage(covers, ReturnToLibrary, model, message => SyncWarning?.Invoke(message));
        details = page;
        LibraryGrid.IsHitTestVisible = false;
        DetailsHost.Children.Clear();
        // 首次测量完成后再计时，避免创建卡片和布局占用缩放的前半段。
        void Begin(object sender, RoutedEventArgs args)
        {
            page.Loaded -= Begin;
            if (details != page) return;
            Motion.Swap(LibraryGrid, page, DetailsHost, anchor, compactScale, true, () =>
            {
                if (details == page) LibraryGrid.Visibility = Visibility.Collapsed;
            });
        }
        page.Loaded += Begin;
        DetailsHost.Children.Add(page);
        page.Display(tile);
    }

    public void ReturnToLibrary()
    {
        if (details is not { } page) return;
        details = null;
        page.IsHitTestVisible = false;
        LibraryGrid.Visibility = Visibility.Visible;
        LibraryGrid.IsHitTestVisible = true;
        if (!page.IsLoaded)
        {
            DetailsHost.Children.Remove(page);
            return;
        }
        Motion.Swap(LibraryGrid, page, DetailsHost, anchor, compactScale, false, () =>
        {
            if (page.Parent == DetailsHost) DetailsHost.Children.Remove(page);
        });
    }
}
