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

    public MainWindow()
    {
        InitializeComponent();
        Title = L.T("开罗游戏工具箱");

        // 自绘标题栏 + Mica（跟随设置的浅色/深色主题）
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

        // 事件接线
        NavView.SelectedItem = LibraryNavItem;
        SettingsPage.SettingsChanged += (_, _) => _ = LibraryPage.RefreshAsync();
        SettingsPage.ThemeChanged += (_, preference) => ApplyTheme(preference);
        SettingsPage.LanguageChanged += (_, _) => ApplyLanguage();

        ApplyTheme(SettingsService.Instance.Current.ThemePreference);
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
        var tag = (args.SelectedItem as NavigationViewItem)?.Tag?.ToString();
        bool library = tag == "library";
        bool settings = tag == "settings";
        LibraryPage.Visibility = library ? Visibility.Visible : Visibility.Collapsed;
        SettingsPage.Visibility = settings ? Visibility.Visible : Visibility.Collapsed;
        AboutPage.Visibility = tag == "about" ? Visibility.Visible : Visibility.Collapsed;
        LibraryPage.SetPageActive(library);
        PageMotion.Enter(library ? LibraryPage : settings ? SettingsPage : AboutPage);
        if (library) _ = LibraryPage.RefreshAsync(); // 回到库页自动重扫，联网封面复用内存缓存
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
        LibraryPage = new LibraryPage { Visibility = Visibility.Collapsed };
        SettingsPage = new SettingsPage();
        AboutPage = new AboutPage { Visibility = Visibility.Collapsed };
        PageHost.Children.Add(LibraryPage); PageHost.Children.Add(SettingsPage); PageHost.Children.Add(AboutPage);
        SettingsPage.SettingsChanged += (_, _) => _ = LibraryPage.RefreshAsync();
        SettingsPage.ThemeChanged += (_, preference) => ApplyTheme(preference);
        SettingsPage.LanguageChanged += (_, _) => ApplyLanguage();
        Title = L.T("开罗游戏工具箱"); AppTitle.Text = Title;
        foreach (var item in NavView.MenuItems.OfType<NavigationViewItem>())
            item.Content = item.Tag?.ToString() switch { "library" => L.T("游戏库"), "settings" => L.T("设置"), _ => L.T("关于") };
    }
}
