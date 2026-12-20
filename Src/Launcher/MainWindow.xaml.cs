using Microsoft.UI.Composition.SystemBackdrops;
using KairosoftGameToolbox.Core.Settings;
using KairosoftGameToolbox.Core;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using System.Runtime.InteropServices;
using Windows.Graphics;
using Windows.System;
using Windows.UI.Core;

namespace KairosoftGameToolbox;

public sealed partial class MainWindow : Window
{
    public ShellViewModel Model { get; }
    private Services.TrayIcon? tray;
    private bool exiting;
    private bool hidden;
    private long hiddenAt;
    private bool trimmed;
    private Action? resumeImages;
    private bool wasMaximized;

    private readonly Views.LocalGamesPage localPage;

    internal void LaunchShortcut(Services.LocalShortcut shortcut)
    {
        ShowToolbox();
        localPage.LaunchShortcut(shortcut);
    }

    internal void ExitToolbox()
    {
        if (exiting) return;
        exiting = true;
        Model.Save();
        Close();
    }

    internal void ShowToolbox()
    {
        if (exiting) return;
        if (hidden) AppWindow.Show();
        hidden = false;
        resumeImages?.Invoke();
        if (AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Minimized } p)
        {
            if (wasMaximized) p.Maximize();
            else p.Restore();
        }
        if (!Model.CloseToMinimize) tray?.Hide();
        Activate();
    }

    public MainWindow(ShellViewModel model, ViewModels.LibraryViewModel library, Services.CoverService covers)
    {
        Model = model;
        try { Services.ModMenus.Load(); }
        catch (Exception ex) { BetaLog.Write("读取模组设置失败", ex); }
        InitializeComponent();

        Title = AppName.Text = ProductVersion.IsBeta ? $"{ShellText.Title}（{ProductVersion.Display}）" : ShellText.Title;
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(TitleBar);
        SetWindowIcons();
        Root.Loaded += (_, _) => UpdateCaptionColors();
        Root.ActualThemeChanged += (_, _) => UpdateCaptionColors();
        Model.Notification += Notices.Show;
        ApplyBackdrop();
        Model.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(Model.Backdrop)) ApplyBackdrop();
            if (args.PropertyName == nameof(Model.CloseToMinimize) && !hidden)
            {
                if (Model.CloseToMinimize) tray?.Show();
                else tray?.Hide();
            }
        };

        FitWindow(Model.Bounds ?? DefaultBounds());
        RememberBounds();
        // 等拖动结束再按目标屏幕的工作区校正，避免跨屏时把窗口拉回原屏。
        var fitTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
        fitTimer.Tick += (_, _) =>
        {
            if (IsDown(VirtualKey.LeftButton)) return;
            fitTimer.Stop();
            if (AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Restored })
                FitWindow(CurrentBounds());
        };
        Closed += (_, _) => fitTimer.Stop();
        AppWindow.Changed += (_, args) =>
        {
            if ((args.DidPositionChange || args.DidSizeChange) &&
                AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Restored })
            {
                RememberBounds();
                fitTimer.Stop();
                fitTimer.Start();
            }
        };
        AppWindow.Closing += (_, args) =>
        {
            Model.Save();
            if (exiting || !Model.CloseToMinimize || AppWindow.Presenter is not OverlappedPresenter p) return;
            if (tray?.Show() != true) return;
            args.Cancel = true;
            p.Minimize();
        };

        LibraryItem.Content = ShellText.Library;
        var libraryPage = new Views.LibraryPage(library, covers);
        void Warn(string message) => Model.Notify(message, InfoBarSeverity.Warning);
        libraryPage.SyncWarning += Warn;
        library.Runtime.Warning += Warn;
        library.Clock.Warning += Warn;
        Closed += (_, _) => library.Clock.Dispose();
        OverlappedPresenterState? restoreAfterPlay = null;
        AppWindow.Changed += (_, _) =>
        {
            if (AppWindow.Presenter is OverlappedPresenter p && p.State != OverlappedPresenterState.Minimized)
            {
                wasMaximized = p.State == OverlappedPresenterState.Maximized;
                restoreAfterPlay = null;
            }
        };
        library.Runtime.Playing += playing =>
        {
            if (AppWindow.Presenter is not OverlappedPresenter presenter) return;
            if (playing)
            {
                if (!Model.MinimizeOnPlay || presenter.State == OverlappedPresenterState.Minimized) return;
                restoreAfterPlay = presenter.State;
                presenter.Minimize();
            }
            else if (restoreAfterPlay is { } previous && presenter.State == OverlappedPresenterState.Minimized)
            {
                restoreAfterPlay = null;
                if (hidden) AppWindow.Show();
                hidden = false;
                resumeImages?.Invoke();
                if (!Model.CloseToMinimize) tray?.Hide();
                if (previous == OverlappedPresenterState.Maximized) presenter.Maximize();
                else presenter.Restore();
            }
        };
        covers.DownloadWarning += Warn;
        Library.Content = libraryPage;
        localPage = new Views.LocalGamesPage(this, library, covers);
        LocalHost.Content = localPage;
        resumeImages = () =>
        {
            if (!covers.Suspended) return;
            covers.Resume();
            libraryPage.ResumeImages();
            localPage.SetVisible(LocalHost.Visibility == Visibility.Visible);
        };
        var openedAt = Environment.TickCount64;
        var monitor = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        monitor.Tick += async (_, _) =>
        {
            if (Environment.TickCount64 - openedAt >= TimeSpan.FromSeconds(604800).TotalMilliseconds)
            {
                monitor.Stop();
                ExitToolbox();
                return;
            }
            if (hidden && !exiting)
            {
                var elapsed = Environment.TickCount64 - hiddenAt;
                if (!trimmed && elapsed >= 60000)
                {
                    covers.Trim(false);
                    trimmed = true;
                }
                if (!covers.Suspended && elapsed >= 300000)
                {
                    covers.Trim(true);
                    libraryPage.SuspendImages();
                    localPage.SetVisible(false, release: true);
                }
            }
            await library.PollSteamAsync();
        };
        monitor.Start();
        Closed += (_, _) => monitor.Stop();
        SettingsItem.Content = ShellText.Settings;
        void UpdatePaneToggle()
        {
            PaneChevron.Glyph = Nav.IsPaneOpen ? "\uE76B" : "\uE76C";
            PaneToggle.Content = Nav.IsPaneOpen ? "收起导航栏" : "展开导航栏";
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(PaneToggle, (string)PaneToggle.Content);
        }
        Nav.ItemInvoked += (_, args) =>
        {
            if (ReferenceEquals(args.InvokedItemContainer, LibraryItem)) libraryPage.ReturnToLibrary();
            if (!ReferenceEquals(args.InvokedItemContainer, PaneToggle)) return;
            // 紧凑模式会在菜单调用结束时自动关闭侧栏，等它处理完再应用用户选择。
            var open = !Nav.IsPaneOpen;
            Nav.DispatcherQueue.TryEnqueue(() => Nav.IsPaneOpen = open);
        };
        Nav.RegisterPropertyChangedCallback(NavigationView.IsPaneOpenProperty,
            (_, _) => UpdatePaneToggle());
        UpdatePaneToggle();
        AboutItem.Content = ShellText.About;
        // 首次激活可能把键盘焦点落在首个导航项。只在启动时隐藏它的焦点框。
        LibraryItem.UseSystemFocusVisuals = false;
        Root.PreviewKeyDown += RestoreFocusVisuals;
        LibraryItem.LostFocus += RestoreFocusVisuals;
        void RestoreFocusVisuals(object sender, RoutedEventArgs args)
        {
            Root.PreviewKeyDown -= RestoreFocusVisuals;
            LibraryItem.LostFocus -= RestoreFocusVisuals;
            LibraryItem.ClearValue(UIElement.UseSystemFocusVisualsProperty);
        }

        // 侧栏内逐项移动，离开首尾时交回 WinUI 处理页面焦点。
        NavigationViewItem[] paneItems = [LibraryItem, LocalItem, AboutItem, SettingsItem, PaneToggle];
        Root.PreviewKeyDown += (_, args) =>
        {
            if (args.Key != VirtualKey.Tab || IsDown(VirtualKey.Control) || IsDown(VirtualKey.Menu)) return;
            if (FocusManager.GetFocusedElement(Root.XamlRoot) is not NavigationViewItem current) return;
            int index = Array.IndexOf(paneItems, current);
            if (index < 0) return;
            int next = index + (IsDown(VirtualKey.Shift) ? -1 : 1);
            if (next >= 0 && next < paneItems.Length)
                args.Handled = paneItems[next].Focus(FocusState.Keyboard);
        };
        static bool IsDown(VirtualKey key) =>
            (Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(key) & CoreVirtualKeyStates.Down) != 0;

        Nav.SelectedItem = LibraryItem;
        int activeIndex = 0;
        Nav.SelectionChanged += (_, args) =>
        {
            var showLocal = ReferenceEquals(args.SelectedItem, LocalItem);
            var showSettings = ReferenceEquals(args.SelectedItem, SettingsItem);
            var showAbout = ReferenceEquals(args.SelectedItem, AboutItem);
            if (showAbout) AboutHost.Content ??= new Views.AboutPage();
            if (showSettings && SettingsHost.Content == null)
            {
                try
                {
                    SettingsHost.Content = new Views.SettingsPage(this, Model, DefaultBounds, library);
                }
                catch (Exception error)
                {
                    BetaLog.Write("设置页加载失败", error);
                    Nav.SelectedItem = AboutHost.Visibility == Visibility.Visible ? AboutItem : LibraryItem;
                    Model.Notify($"设置页加载失败（0x{error.HResult:X8}）：{error.Message}", InfoBarSeverity.Error);
                    return;
                }
            }
            var showLibrary = !showSettings && !showAbout && !showLocal;
            PageBody.MaxWidth = showLibrary ? double.PositiveInfinity : showAbout ? 1286 : 1080;
            PageBody.BorderThickness = showLibrary ? new Thickness(0) : new Thickness(1, 0, 1, 0);
            Heading.Text = showLocal ? "本地游戏" : showAbout ? ShellText.About : ShellText.Settings;
            Heading.Visibility = showLibrary ? Visibility.Collapsed : Visibility.Visible;
            Library.Visibility = showLibrary ? Visibility.Visible : Visibility.Collapsed;
            if (showLibrary) libraryPage.Render();
            LocalHost.Visibility = showLocal ? Visibility.Visible : Visibility.Collapsed;
            localPage.SetVisible(showLocal);
            AboutHost.Visibility = showAbout ? Visibility.Visible : Visibility.Collapsed;
            SettingsHost.Visibility = showSettings ? Visibility.Visible : Visibility.Collapsed;
            var index = showLibrary ? 0 : showLocal ? 1 : showAbout ? 2 : 3;
            if (activeIndex == index) return;
            var direction = Math.Sign(index - activeIndex);
            activeIndex = index;
            if (!showLibrary) Views.Motion.Enter(Heading, direction * 13, 380);
            Views.Motion.Enter(showLibrary ? Library : showLocal ? LocalHost : showAbout ? AboutHost : SettingsHost,
                direction * 31, 490, .18f, .972f);
        };
    }

    private void ApplyBackdrop()
    {
        SystemBackdrop = Model.Backdrop switch
        {
            "Acrylic" when DesktopAcrylicController.IsSupported() => new DesktopAcrylicBackdrop(),
            "Recommended" or "Acrylic" or "Mica" when MicaController.IsSupported() => new MicaBackdrop(),
            _ => null
        };
        if (Model.Backdrop == "Acrylic" && SystemBackdrop is MicaBackdrop)
            Model.Notify("当前系统不支持亚克力，已改用云母。", InfoBarSeverity.Warning);
        else if (Model.Backdrop != "Solid" && SystemBackdrop == null)
            Model.Notify("当前系统不支持所选窗口材质，已改用纯色。", InfoBarSeverity.Warning);
        SolidSurface.Visibility = SystemBackdrop == null ? Visibility.Visible : Visibility.Collapsed;
    }

    // 任务栏缩略图读取窗口的小图标。直接使用单文件 EXE 中的大小图标。
    private void SetWindowIcons()
    {
        if (Environment.ProcessPath is not { } exe) return;
        var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        ExtractIconExW(exe, 0, out var large, out var small, 1);
        const uint WM_SETICON = 0x0080;
        if (small != 0) SendMessageW(hwnd, WM_SETICON, 0, small);
        if (large != 0) SendMessageW(hwnd, WM_SETICON, 1, large);
        tray = new Services.TrayIcon(hwnd, small != 0 ? small : large,
            () => DispatcherQueue.TryEnqueue(ShowToolbox),
            () => DispatcherQueue.TryEnqueue(ExitToolbox));
        tray.Minimized += () => DispatcherQueue.TryEnqueue(() =>
        {
            if (exiting || hidden || !Model.MinimizeToTray ||
                AppWindow.Presenter is not OverlappedPresenter { State: OverlappedPresenterState.Minimized }) return;
            if (!tray.Show()) return;
            hidden = true;
            trimmed = false;
            hiddenAt = Environment.TickCount64;
            AppWindow.Hide();
        });
        if (Model.CloseToMinimize) tray.Show();
        Closed += (_, _) =>
        {
            exiting = true;
            tray.Dispose();
            if (small != 0) DestroyIcon(small);
            if (large != 0 && large != small) DestroyIcon(large);
        };
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern uint ExtractIconExW(string file, int index, out nint large, out nint small, uint count);

    [DllImport("user32.dll")]
    private static extern nint SendMessageW(nint window, uint message, nint kind, nint icon);

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(nint icon);

    private void UpdateCaptionColors()
    {
        // 系统绘制的窗口按钮不继承 XAML 根元素的主题。
        if (!AppWindowTitleBar.IsCustomizationSupported()) return;
        var bar = AppWindow.TitleBar;
        var dark = Root.ActualTheme == ElementTheme.Dark;
        var foreground = dark ? Microsoft.UI.Colors.White : Microsoft.UI.Colors.Black;
        bar.ButtonForegroundColor = foreground;
        bar.ButtonInactiveForegroundColor = foreground with { A = 150 };
        bar.ButtonHoverForegroundColor = foreground;
        bar.ButtonPressedForegroundColor = foreground;
        bar.ButtonBackgroundColor = Microsoft.UI.Colors.Transparent;
        bar.ButtonInactiveBackgroundColor = Microsoft.UI.Colors.Transparent;
        bar.ButtonHoverBackgroundColor = foreground with { A = 24 };
        bar.ButtonPressedBackgroundColor = foreground with { A = 40 };
    }

    private WindowBounds DefaultBounds()
    {
        var area = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary).WorkArea;
        var width = Math.Min(area.Width, 1280);
        var height = Math.Min(area.Height, 960);
        return new(area.X + (area.Width - width) / 2, area.Y + (area.Height - height) / 2, width, height);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct FrameRect { public int Left, Top, Right, Bottom; }

    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(nint hwnd, int attribute, out FrameRect rect, int size);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(nint hwnd, out FrameRect rect);

    private FrameRect ResizeInsets()
    {
        const int extendedFrameBounds = 9;
        var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        if (!GetWindowRect(hwnd, out var outer) ||
            DwmGetWindowAttribute(hwnd, extendedFrameBounds, out var visible, Marshal.SizeOf<FrameRect>()) != 0 ||
            visible.Right <= visible.Left || visible.Bottom <= visible.Top) return default;
        return new FrameRect
        {
            Left = Math.Max(0, visible.Left - outer.Left),
            Top = Math.Max(0, visible.Top - outer.Top),
            Right = Math.Max(0, outer.Right - visible.Right),
            Bottom = Math.Max(0, outer.Bottom - visible.Bottom)
        };
    }

    private void FitWindow(WindowBounds saved)
    {
        var display = DisplayArea.GetFromRect(new RectInt32(saved.X, saved.Y, saved.Width, saved.Height), DisplayAreaFallback.Nearest);
        var area = display.WorkArea;
        var minWidth = Math.Min(area.Width, 1080);
        var minHeight = Math.Min(area.Height, 900);
        if (AppWindow.Presenter is OverlappedPresenter presenter)
        {
            if (presenter.PreferredMinimumWidth != minWidth) presenter.PreferredMinimumWidth = minWidth;
            if (presenter.PreferredMinimumHeight != minHeight) presenter.PreferredMinimumHeight = minHeight;
        }
        // 系统吸附时，窗口的透明缩放边框会延伸到工作区外。
        var inset = ResizeInsets();
        area.X -= inset.Left;
        area.Y -= inset.Top;
        area.Width += inset.Left + inset.Right;
        area.Height += inset.Top + inset.Bottom;
        var width = Math.Clamp(saved.Width, minWidth, area.Width);
        var height = Math.Clamp(saved.Height, minHeight, area.Height);
        var x = Math.Clamp(saved.X, area.X, area.X + area.Width - width);
        var y = Math.Clamp(saved.Y, area.Y, area.Y + area.Height - height);
        if (CurrentBounds() != new WindowBounds(x, y, width, height))
            AppWindow.MoveAndResize(new RectInt32(x, y, width, height));
    }

    private void RememberBounds() => Model.Bounds = CurrentBounds();

    private WindowBounds CurrentBounds()
    {
        var position = AppWindow.Position;
        var size = AppWindow.Size;
        return new(position.X, position.Y, size.Width, size.Height);
    }
}
