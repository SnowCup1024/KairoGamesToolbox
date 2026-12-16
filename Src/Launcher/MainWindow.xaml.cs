using KairosoftGameToolbox.Core;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Graphics;

namespace KairosoftGameToolbox;

public sealed partial class MainWindow : Window
{
    public ShellViewModel Model { get; }

    public MainWindow(ShellViewModel model)
    {
        Model = model;
        InitializeComponent();

        Title = AppName.Text = ProductVersion.IsBeta ? $"{ShellText.Title}（{ProductVersion.Display}）" : ShellText.Title;
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(TitleBar);
        if (Microsoft.UI.Composition.SystemBackdrops.MicaController.IsSupported())
        {
            SystemBackdrop = new MicaBackdrop();
            Root.Background = null;
        }

        RestoreWindow();
        AppWindow.Changed += (_, args) =>
        {
            if ((args.DidPositionChange || args.DidSizeChange) &&
                AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Restored })
                RememberBounds();
        };
        AppWindow.Closing += (_, _) => Model.Save();

        LibraryItem.Content = Heading.Text = ShellText.Library;
        LibraryMessage.Text = "此版本尚未加载游戏目录。";
        SettingsItem.Content = ShellText.Settings;
        void UpdatePaneToggle()
        {
            PaneChevron.Glyph = Nav.IsPaneOpen ? "\uE76B" : "\uE76C";
            PaneToggle.Content = Nav.IsPaneOpen ? "收起导航栏" : "展开导航栏";
            ToolTipService.SetToolTip(PaneToggle, PaneToggle.Content);
        }
        Nav.ItemInvoked += (_, args) =>
        {
            if (!ReferenceEquals(args.InvokedItemContainer, PaneToggle)) return;
            // 紧凑模式会在菜单调用结束时自动关闭侧栏，等它处理完再应用用户选择。
            var open = !Nav.IsPaneOpen;
            Nav.DispatcherQueue.TryEnqueue(() => Nav.IsPaneOpen = open);
        };
        Nav.RegisterPropertyChangedCallback(NavigationView.IsPaneOpenProperty,
            (_, _) => UpdatePaneToggle());
        UpdatePaneToggle();
        AboutItem.Content = ShellText.About;
        Nav.SelectedItem = LibraryItem;
        Nav.SelectionChanged += (_, args) =>
        {
            var showSettings = ReferenceEquals(args.SelectedItem, SettingsItem);
            var showAbout = ReferenceEquals(args.SelectedItem, AboutItem);
            if (showAbout) AboutHost.Content ??= new Views.AboutPage();
            if (showSettings) SettingsHost.Content ??= new Views.SettingsPage(Model);
            PageBody.MaxWidth = showSettings ? 1080 : showAbout ? 1286 : double.PositiveInfinity;
            PageBody.BorderThickness = showAbout || showSettings ? new Thickness(1, 0, 1, 0) : new Thickness(0);
            Heading.Text = showAbout ? ShellText.About : showSettings ? ShellText.Settings : ShellText.Library;
            Library.Visibility = showSettings || showAbout ? Visibility.Collapsed : Visibility.Visible;
            AboutHost.Visibility = showAbout ? Visibility.Visible : Visibility.Collapsed;
            SettingsHost.Visibility = showSettings ? Visibility.Visible : Visibility.Collapsed;
        };
    }

    private void RestoreWindow()
    {
        var saved = Model.Bounds is { Width: > 0, Height: > 0 } bounds ? bounds : null;
        var display = saved == null ? DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary)
            : DisplayArea.GetFromRect(new RectInt32(saved.X, saved.Y, saved.Width, saved.Height), DisplayAreaFallback.Nearest);
        var area = display.WorkArea;
        var minWidth = Math.Min(area.Width, 1280);
        var minHeight = Math.Min(area.Height, 720);
        if (AppWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.PreferredMinimumWidth = minWidth;
            presenter.PreferredMinimumHeight = minHeight;
        }
        var width = Math.Clamp(saved?.Width ?? 1280, minWidth, area.Width);
        var height = Math.Clamp(saved?.Height ?? 860, minHeight, area.Height);
        var x = Math.Clamp(saved?.X ?? area.X + (area.Width - width) / 2, area.X, area.X + area.Width - width);
        var y = Math.Clamp(saved?.Y ?? area.Y + (area.Height - height) / 2, area.Y, area.Y + area.Height - height);
        AppWindow.MoveAndResize(new RectInt32(x, y, width, height));
        RememberBounds();
    }

    private void RememberBounds()
    {
        var position = AppWindow.Position;
        var size = AppWindow.Size;
        Model.Bounds = new(position.X, position.Y, size.Width, size.Height);
    }
}
