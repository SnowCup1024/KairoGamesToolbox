using KairosoftGameToolbox.Core.Settings;
using KairosoftGameToolbox.Core;
using KairosoftGameToolbox.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.ApplicationModel.DataTransfer;

namespace KairosoftGameToolbox.Views;

public sealed record SettingChange(string Name, string Before, string After);

public sealed record LogEntry(string Event, string Metadata, string Details)
{
    public Visibility HasDetails => Details.Length == 0 ? Visibility.Collapsed : Visibility.Visible;

    public static LogEntry Parse(string raw)
    {
        var lines = raw.Split('\n', 2);
        var header = lines[0].TrimEnd();
        var details = lines.Length == 2 ? lines[1].TrimEnd() : "";
        var version = header.IndexOf(" [", StringComparison.Ordinal);
        var process = header.IndexOf("] PID ", StringComparison.Ordinal);
        var message = process < 0 ? -1 : header.IndexOf(' ', process + 6);
        if (version < 0 || process <= version + 2 || message < 0)
            return new(header, "", details);
        var metadata = $"{header[..version]}    ·    v{header[(version + 2)..process]}    ·    {header[(process + 2)..message]}";
        return new(header[(message + 1)..], metadata, details);
    }
}

public sealed partial class SettingsPage : UserControl
{
    public ShellViewModel Model { get; }

    private readonly ViewModels.LibraryViewModel library;

    private readonly Func<WindowBounds> defaultBounds;

    private readonly Window owner;

    public SettingsPage(Window owner, ShellViewModel model, Func<WindowBounds> defaultBounds, ViewModels.LibraryViewModel library)
    {
        this.owner = owner;
        Model = model;
        this.library = library;
        this.defaultBounds = defaultBounds;
        InitializeComponent();
        SyncDetails.SizeChanged += (_, e) =>
        {
            if (e.NewSize.Width != e.PreviousSize.Width) LayoutSyncDetails();
        };
        Motion.Feedback(Scan);
        Motion.Feedback(SaveKeyButton);
        Motion.Feedback(RemoveKey);
        Themes.Configure(false, index =>
        {
            Model.Theme = ThemeValues[index];
            Themes.Select(index);
        });
        Materials.Configure(true, index =>
        {
            Model.Backdrop = MaterialValues[index];
            Materials.Select(index);
        });
        ShowAppearance();
        ArrangePreview(ThemeRow, Themes);
        ArrangePreview(MaterialRow, Materials);
        AppearanceSection.Configure("外观", "\uE790", false);
        WindowSection.Configure("窗口与托盘", "\uE7F4", false);
        ModSection.Configure("模组管理", "\uE74C", false);
        Motion.Feedback(DependencyButton);
        FunctionKey.ItemsSource = Enumerable.Range(1, 12).Select(i => $"F{i}").ToArray();
        MenuKey.Content = ModMenus.Current.ToString();
        _ = RefreshDependencyAsync();
        DiagnosticsSection.Configure("日志与诊断", "\uE9D9", false);
        MaintenanceSection.Configure("应用维护", "\uE90F", false);
        SteamSection.Configure("Steam", null, false);
        void RefreshSteam()
        {
            var steam = library.Steam;
            LayoutSyncDetails();
            SteamPath.Text = steam.PathLabel;
            SteamAccount.Text = steam.AccountLabel;
            SteamSync.Text = steam.Connected ? steam.Status : "";
            Scan.IsEnabled = ChooseSteam.IsEnabled = AutoSteam.IsEnabled = !steam.Scanning;
            ChooseSteam.Visibility = steam.MissingRoot ? Visibility.Visible : Visibility.Collapsed;
            AutoSteam.Visibility = string.IsNullOrEmpty(SteamSession.ManualRoot) ? Visibility.Collapsed : Visibility.Visible;
            if (keyAccount != steam.SteamId)
            {
                keyAccount = steam.SteamId;
                ApiKey.Password = "";
            }
            UpdateKeyControls();
        }
        ApiKey.PasswordChanged += (_, _) => UpdateKeyControls();
        Scan.Click += async (_, _) => await library.ScanAsync();
        library.Steam.PropertyChanged += (_, _) => RefreshSteam();
        RefreshSteam();
        ConfigurePending(Updates, "更新", "\uE895", "启动时检查更新", "更新渠道", "手动检查更新");
        foreach (var section in new[] { AppearanceSection, WindowSection, SteamSection })
            section.ExpandInitially();
    }

    private void EditMenuKey(object sender, object args) => SelectMenuKey(ModMenus.Current);
    private void ResetMenuKey(object sender, RoutedEventArgs args) => SelectMenuKey(ModMenus.Default);

    private void SelectMenuKey(ModShortcut key)
    {
        UseCtrl.IsChecked = key.Ctrl;
        UseAlt.IsChecked = key.Alt;
        UseShift.IsChecked = key.Shift;
        FunctionKey.SelectedIndex = key.Function - 1;
    }

    private async void SaveMenuKey(object sender, RoutedEventArgs args)
    {
        if (FunctionKey.SelectedIndex < 0) return;
        var key = new ModShortcut(UseCtrl.IsChecked == true, UseAlt.IsChecked == true,
            UseShift.IsChecked == true, FunctionKey.SelectedIndex + 1);
        MenuEditor.Hide();
        MenuKey.IsEnabled = false;
        try
        {
            int failed = await ModMenus.ApplyAsync(key, library.ModRoots().ToArray());
            MenuKey.Content = key.ToString();
            if (failed > 0) Model.Notify($"快捷键已保存，{failed} 个副本同步失败。请检查目录权限后重新保存。");
        }
        catch (Exception ex)
        {
            BetaLog.Write("保存模组设置失败", ex);
            Model.Notify("无法保存模组快捷键，请检查设置文件和目录权限。");
        }
        finally { MenuKey.IsEnabled = true; }
    }

    private void LayoutSyncDetails()
    {
        var text = library.Steam.SyncDetails;
        int split = text.IndexOf('（');
        if (split > 0 && SyncDetails.ActualWidth > 0)
        {
            var measure = new TextBlock { Text = text, Style = SyncDetails.Style, TextWrapping = TextWrapping.NoWrap };
            measure.Measure(new Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity));
            if (measure.DesiredSize.Width > SyncDetails.ActualWidth) text = text.Insert(split, "\n");
        }
        SyncDetails.Text = text;
    }

    private bool? dependencyReady;
    private CancellationTokenSource? download;

    private async Task RefreshDependencyAsync()
    {
        try
        {
            var missing = await ModDependency.MissingAsync();
            dependencyReady = missing.Length == 0;
            DependencyStatus.Text = missing.Length switch
            {
                0 => ModDependency.Label + " · 已下载",
                1 => $"BepInEx 6 · 待补充 {missing[0].Runtime} x86 · {missing[0].Length / 1048576d:F1} MiB",
                _ => ModDependency.Label + " · 36.5 MiB"
            };
            DependencyButton.Content = dependencyReady == true ? "卸载" : "下载";
            DependencyButton.IsEnabled = true;
        }
        catch (Exception error)
        {
            dependencyReady = null;
            BetaLog.Write("检查模组依赖失败", error);
            DependencyStatus.Text = "无法读取共用依赖，请检查目录权限。";
            DependencyButton.Content = "重试";
            DependencyButton.IsEnabled = true;
        }
    }

    private async void ChangeDependency(object sender, RoutedEventArgs e)
    {
        if (download != null)
        {
            DependencyButton.IsEnabled = false;
            download.Cancel();
            return;
        }
        DependencyButton.IsEnabled = false;
        try
        {
            if (dependencyReady == null) return;
            DependencyButton.Content = dependencyReady == true ? "卸载中…" : "下载中…";
            if (dependencyReady == true) ModDependency.Remove();
            else
            {
                using var request = download = new CancellationTokenSource();
                DependencyProgress.Visibility = Visibility.Visible;
                DependencyProgress.Value = 0;
                DependencyButton.Content = "取消";
                DependencyButton.IsEnabled = true;
                DependencyStatus.Text = "正在连接…";
                await ModDependency.DownloadAsync(new Progress<Transfer>(p =>
                {
                    if (download != request) return;
                    DependencyProgress.Value = p.Percent;
                    DependencyStatus.Text = p.Label;
                }), request.Token);
            }
        }
        catch (OperationCanceledException) when (download?.IsCancellationRequested == true) { }
        catch (Exception error)
        {
            BetaLog.Write("管理模组依赖失败", error);
            Model.Notify(error is InvalidDataException ? "共用依赖校验失败，请重新下载。" :
                dependencyReady == true ? "卸载失败，请检查文件占用和权限。" : "下载失败，请检查网络和目录权限。", InfoBarSeverity.Error);
        }
        finally
        {
            download = null;
            DependencyProgress.Visibility = Visibility.Collapsed;
            DependencyButton.IsEnabled = false;
            await RefreshDependencyAsync();
        }
    }

    private async void ChooseSteamRoot(object sender, RoutedEventArgs e)
    {
        try
        {
            string? path = null;
            if (ReferenceEquals(sender, ChooseSteam))
            {
                var picker = new Windows.Storage.Pickers.FolderPicker();
                picker.FileTypeFilter.Add("*");
                WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(owner));
                var folder = await picker.PickSingleFolderAsync();
                if (folder == null) return;
                path = folder.Path;
                if (!SteamSession.IsInstallation(path))
                {
                    Model.Notify("请选择包含 steam.exe 和 steamclient64.dll 的 Steam 安装目录。", InfoBarSeverity.Warning);
                    return;
                }
            }
            SteamSession.SetRoot(path);
            await library.ScanAsync();
        }
        catch (Exception error)
        {
            BetaLog.Write("选择 Steam 安装目录失败", error);
            Model.Notify("无法应用 Steam 路径，请检查目录和设置权限。", InfoBarSeverity.Error);
        }
    }

    private ulong? keyAccount;
    private bool savingKey;

    private void UpdateKeyControls()
    {
        var saved = keyAccount is ulong id && SteamWebApi.HasKey(id);
        var entered = !string.IsNullOrWhiteSpace(ApiKey.Password);
        ApiKey.PlaceholderText = keyAccount == null ? "请先登录 Steam 并重新扫描" :
            !saved ? "输入密钥" :
            library.Steam.Scanning ? "正在同步…" :
            "已保存，输入新密钥可替换";
        ApiKey.IsEnabled = keyAccount != null && !savingKey;
        SaveKeyButton.IsEnabled = ApiKey.IsEnabled && entered;
        SaveKeyButton.Content = savingKey ? "保存中…" : "保存";
        RemoveKey.Visibility = saved ? Visibility.Visible : Visibility.Collapsed;
        RemoveKey.IsEnabled = !savingKey;
    }

    private async void OpenKeyPage(object sender, RoutedEventArgs e)
    {
        try
        {
            if (await Windows.System.Launcher.LaunchUriAsync(new Uri("https://steamcommunity.com/dev/apikey"))) return;
        }
        catch (System.Runtime.InteropServices.COMException) { }
        Model.Notify("无法打开 Steam 密钥申请页面。", InfoBarSeverity.Error);
    }

    private async void SaveKey(object sender, RoutedEventArgs e)
    {
        if (savingKey || keyAccount is not ulong id) return;
        if (SteamSession.Current().SteamId != id)
        {
            Model.Notify("Steam 账号已变化，请重新扫描。", InfoBarSeverity.Warning);
            return;
        }
        var input = ApiKey.Password.Trim();
        if (input.Length == 0) return;
        savingKey = true;
        UpdateKeyControls();
        try
        {
            await SteamWebApi.SaveAsync(id, input);
        }
        catch (Exception)
        {
            Model.Notify("无法保存密钥，请检查 Windows 用户和存储权限。", InfoBarSeverity.Error);
            return;
        }
        finally
        {
            savingKey = false;
            UpdateKeyControls();
        }
        if (keyAccount == id)
        {
            ApiKey.Password = "";
            Model.Notify("Steam 密钥已加密保存。");
        }
        await library.ScanAsync();
    }

    private async void ForgetKey(object sender, RoutedEventArgs e)
    {
        if (savingKey || keyAccount is not ulong id) return;
        try
        {
            SteamWebApi.Remove(id);
            ApiKey.Password = "";
            UpdateKeyControls();
            await library.ScanAsync();
            Model.Notify("已移除此账号的本地密钥，Steam 上的密钥仍然有效。");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Model.Notify("无法移除密钥，请检查存储权限。", InfoBarSeverity.Error);
        }
    }

    private static readonly ElementTheme[] ThemeValues = [ElementTheme.Default, ElementTheme.Light, ElementTheme.Dark];
    private static readonly string[] MaterialValues = ["Recommended", "Solid", "Mica", "Acrylic"];

    private void ShowAppearance()
    {
        Themes.Select(Array.IndexOf(ThemeValues, Model.Theme));
        Materials.Select(Array.IndexOf(MaterialValues, Model.Backdrop));
    }

    private static void ArrangePreview(Grid row, AppearancePicker choices)
    {
        row.SizeChanged += (_, args) =>
        {
            var narrow = args.NewSize.Width < 554;
            Grid.SetRow(choices, narrow ? 1 : 0);
            Grid.SetColumn(choices, narrow ? 0 : 1);
            choices.Margin = new Thickness(0, narrow ? 12 : 0, 0, 0);
        };
    }

    private async void OpenFolder(object sender, RoutedEventArgs e)
    {
        try
        {
            Directory.CreateDirectory(AppPaths.Root);
            if (await Windows.System.Launcher.LaunchFolderPathAsync(AppPaths.Root)) return;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException) { }
        Model.Notify("无法打开应用数据目录，请检查访问权限。", InfoBarSeverity.Error);
    }

    private bool readingLog;
    private async void ViewLog(object sender, RoutedEventArgs e)
    {
        if (readingLog) return;
        readingLog = true;
        try
        {
            var errors = sender is Button { Tag: "Errors" };
            var entries = await Task.Run(() => BetaLog.Recent(errors));
            if (!IsLoaded) return;
            var title = errors ? "异常记录" : "运行日志";
            var root = XamlRoot;
            var dialog = new ContentDialog
            {
                XamlRoot = root, RequestedTheme = ActualTheme,
                Title = new StackPanel
                {
                    Orientation = Orientation.Horizontal, Spacing = 10,
                    Children =
                    {
                        new FontIcon { Glyph = errors ? "\uE7BA" : "\uE9F9", FontSize = 19 },
                        new TextBlock { Text = title, FontSize = 20, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold },
                        new TextBlock { Text = $"{entries.Length} 条", FontSize = 13, Opacity = .65, VerticalAlignment = VerticalAlignment.Center }
                    }
                },
                PrimaryButtonText = entries.Length > 0 ? "复制全部" : "",
                CloseButtonText = "关闭",
                Content = entries.Length == 0
                    ? new TextBlock { Text = $"暂无{title}", Opacity = .7, HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center }
                    : new ScrollViewer
                    {
                        HorizontalScrollMode = ScrollMode.Disabled, HorizontalContentAlignment = HorizontalAlignment.Stretch,
                        Content = new ItemsRepeater
                        {
                            ItemsSource = entries.Select(LogEntry.Parse).ToArray(),
                            ItemTemplate = (DataTemplate)Resources["LogEntry"]
                        }
                    }
            };
            var width = Math.Min(680, Math.Max(1, root.Size.Width - 48));
            var height = Math.Min(560, Math.Max(1, root.Size.Height - 48));
            dialog.Resources["ContentDialogMinWidth"] = dialog.Resources["ContentDialogMaxWidth"] = width;
            dialog.Resources["ContentDialogMinHeight"] = dialog.Resources["ContentDialogMaxHeight"] = height;
            dialog.PrimaryButtonClick += (_, args) =>
            {
                args.Cancel = true;
                try
                {
                    var data = new DataPackage();
                    data.SetText(string.Join("\r\n\r\n", entries));
                    Clipboard.SetContent(data);
                    dialog.PrimaryButtonText = "已复制";
                }
                catch (Exception) { dialog.PrimaryButtonText = "复制失败，重试"; }
            };
            await dialog.ShowAsync();
        }
        catch (Exception ex)
        {
            BetaLog.Write("查看日志失败", ex);
            Model.Notify("无法显示日志，请检查日志目录。", InfoBarSeverity.Error);
        }
        finally { readingLog = false; }
    }

    private async void ResetSettings(object sender, RoutedEventArgs e)
    {
        var changes = new List<SettingChange>();
        if (Model.Theme != ElementTheme.Default)
            changes.Add(new("应用主题", Model.Theme == ElementTheme.Light ? "浅色" : "深色", "跟随系统"));
        if (Model.Backdrop != "Recommended")
            changes.Add(new("窗口材质", Model.Backdrop switch { "Mica" => "云母", "Acrylic" => "亚克力", _ => "纯色" }, "推荐搭配"));
        if (!Model.RememberWindow)
            changes.Add(new("记忆窗口", "关", "开"));
        else if (Model.Bounds is { } current)
        {
            var target = defaultBounds();
            if (current.Width != target.Width || current.Height != target.Height)
                changes.Add(new("窗口大小", $"{current.Width} × {current.Height}", $"{target.Width} × {target.Height}"));
            if (current.X != target.X || current.Y != target.Y)
                changes.Add(new("窗口位置", $"({current.X}, {current.Y})", $"居中 ({target.X}, {target.Y})"));
        }
        if (!Model.MinimizeToTray) changes.Add(new("最小化到托盘", "关", "开"));
        if (Model.CloseToMinimize) changes.Add(new("关闭时最小化", "开", "关"));
        if (!Model.MinimizeOnPlay)
            changes.Add(new("启动后最小化", "关", "开"));
        if (changes.Count == 0)
        {
            Model.Notify("当前已是默认设置。", InfoBarSeverity.Informational);
            return;
        }

        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot, RequestedTheme = ActualTheme,
            Title = DialogDesign.Heading("恢复默认设置？", "\uE777"), CornerRadius = new(16),
            Content = new StackPanel
            {
                Spacing = 8,
                Children =
                {
                    (FrameworkElement)((DataTemplate)Resources["ChangeHeader"]).LoadContent(),
                    new ItemsControl { ItemsSource = changes, ItemTemplate = (DataTemplate)Resources["ChangeRow"] },
                    new TextBlock
                    {
                        Text = changes.Any(change => change.Name is "窗口大小" or "窗口位置")
                            ? "窗口大小与位置在下次启动时生效。游戏数据和缓存将保留。"
                            : "游戏数据和缓存将保留。",
                        TextWrapping = TextWrapping.Wrap, Opacity = .72, FontSize = 12
                    }
                }
            },
            PrimaryButtonText = "恢复默认", CloseButtonText = "取消",
            DefaultButton = ContentDialogButton.Close
        };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;
        Model.ResetAppearance();
        ShowAppearance();
        if (!Model.SaveFailed) Model.Notify("已恢复默认设置。");
    }

    private static void ConfigurePending(SettingsSection section, string name, string? glyph, params string[] items)
    {
        section.Configure(name, glyph, true);
        var list = new StackPanel { Spacing = 12, Margin = new Thickness(38, 0, 0, 0), Padding = new Thickness(0, 12, 0, 12) };
        foreach (var item in items) list.Children.Add(new TextBlock { Text = item, Opacity = .72 });
        section.Body = list;
    }
}
