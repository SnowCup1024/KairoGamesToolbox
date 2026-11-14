using KairosoftGameToolbox.Services;
using KairosoftGameToolbox.Views;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Graphics;

namespace KairosoftGameToolbox;

public sealed partial class MainWindow : Window
{
    private const int InitialWindowWidth = 1280;
    private const int InitialWindowHeight = 860;

    private SettingsPage? settingsPage;
    private AboutPage? aboutPage;
    private FrameworkElement? activePage;

    public MainWindow()
    {
        InitializeComponent();
        Title = L.T("开罗游戏工具箱");

        // 自绘标题栏与系统背景跟随应用主题。
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);
        SystemBackdrop = Microsoft.UI.Composition.SystemBackdrops.DesktopAcrylicController.IsSupported()
            ? new DesktopAcrylicBackdrop() : new MicaBackdrop();

        // 设置还原尺寸，再最大化；内容独立按实际可用的 XAML 尺寸缩小。
        var area = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary);
        var work = area.WorkArea;
        // 仅工作区不足时放宽 1280×720 的最小限制。
        var minimum = WindowLayout.MinimumSize(work.Width, work.Height);
        int w = Math.Min(InitialWindowWidth, work.Width);
        int h = Math.Min(InitialWindowHeight, work.Height);
        if (AppWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.PreferredMinimumWidth = minimum.Width;
            presenter.PreferredMinimumHeight = minimum.Height;
        }

        AppWindow.Resize(new SizeInt32(w, h));
        AppWindow.Move(new PointInt32(work.X + (work.Width - w) / 2, work.Y + (work.Height - h) / 2));

        if (AppWindow.Presenter is OverlappedPresenter initialPresenter) initialPresenter.Maximize();

        ApplyTheme(SettingsService.Instance.Current.ThemePreference);
        NavView.SelectedItem = LibraryNavItem;
        ShowPage("library");
    }

    private void ContentViewport_Loaded(object sender, RoutedEventArgs e) =>
        UpdateContentLayout(ContentViewport.ActualWidth, ContentViewport.ActualHeight);

    private void ContentViewport_SizeChanged(object sender, SizeChangedEventArgs e) =>
        UpdateContentLayout(e.NewSize.Width, e.NewSize.Height);

    private void UpdateContentLayout(double width, double height)
    {
        // Measure the stretched parent viewport, never the Viewbox's content-dependent size.
        var layout = WindowLayout.Fit(width, height);
        if (layout.Width <= 0 || layout.Height <= 0) return;
        ScaledContent.Width = layout.Width;
        ScaledContent.Height = layout.Height;
        var paneMode = layout.Width < 1000 ? NavigationViewPaneDisplayMode.LeftCompact : NavigationViewPaneDisplayMode.Left;
        if (NavView.PaneDisplayMode != paneMode)
        {
            NavView.PaneDisplayMode = paneMode;
            NavView.IsPaneOpen = paneMode == NavigationViewPaneDisplayMode.Left;
        }
    }
    private void NavView_SelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        if (args.SelectedItem is NavigationViewItem { Tag: string tag })
            ShowPage(tag);
    }

    private void ShowPage(string tag)
    {
        FrameworkElement page = tag switch
        {
            "settings" => settingsPage ??= CreateSettingsPage(),
            "about" => aboutPage ??= new AboutPage(),
            _ => LibraryPage,
        };
        if (ReferenceEquals(activePage, page)) return;

        var animate = activePage != null;
        if (activePage != null) activePage.Visibility = Visibility.Collapsed;
        if (!PageHost.Children.Contains(page)) PageHost.Children.Add(page);
        activePage = page;
        page.Visibility = Visibility.Visible;
        LibraryPage.SetPageActive(ReferenceEquals(page, LibraryPage));
        if (animate) PageMotion.Enter(page);
    }

    private SettingsPage CreateSettingsPage()
    {
        var page = new SettingsPage();
        page.SettingsChanged += (_, _) => _ = LibraryPage.RefreshAsync();
        page.LibrarySortChanged += (_, _) => LibraryPage.ApplySortOrder();
        page.ThemeChanged += (_, preference) => ApplyTheme(preference);
        page.LanguageChanged += (_, _) => ApplyLanguage();
        return page;
    }

    public void ApplyTheme(string? preference)
    {
        RootGrid.RequestedTheme = preference switch
        {
            "dark" => ElementTheme.Dark,
            "light" => ElementTheme.Light,
            _ => ElementTheme.Default
        };
    }

    private void ApplyLanguage()
    {
        LibraryPage.SetPageActive(false);
        PageHost.Children.Clear();
        activePage = null;
        settingsPage = null;
        aboutPage = null;
        LibraryPage = new LibraryPage { Visibility = Visibility.Collapsed };
        Title = L.T("开罗游戏工具箱"); AppTitle.Text = Title;
        foreach (var item in NavView.MenuItems.OfType<NavigationViewItem>())
            item.Content = item.Tag?.ToString() switch { "library" => L.T("游戏库"), "settings" => L.T("设置"), _ => L.T("关于") };
        ShowPage((NavView.SelectedItem as NavigationViewItem)?.Tag as string ?? "library");
    }
}
