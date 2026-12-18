using KairosoftGameToolbox.Core.Settings;
using KairosoftGameToolbox.Core;
using KairosoftGameToolbox.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace KairosoftGameToolbox.Views;

public sealed record SettingChange(string Name, string Before, string After);

public sealed partial class SettingsPage : UserControl
{
    public ShellViewModel Model { get; }

    private readonly ViewModels.LibraryViewModel library;
    private readonly CoverService covers;

    private readonly Func<WindowBounds> defaultBounds;

    public SettingsPage(ShellViewModel model, CoverService covers, Func<WindowBounds> defaultBounds, ViewModels.LibraryViewModel library)
    {
        Model = model;
        this.library = library;
        this.covers = covers;
        this.defaultBounds = defaultBounds;
        InitializeComponent();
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
        Storage.Configure("存储与缓存", "\uEDA2", false);
        Storage.Opening += () =>
        {
            FindName(nameof(StorageDetails));
            UpdateUsage();
        };

        ConfigurePending(LibrarySection, "游戏库", null, "游戏封面显示方式", "启动时自动扫描", "非 Steam 游戏管理");
        SteamSection.Configure("Steam", null, false);
        void RefreshSteam()
        {
            var steam = library.Steam;
            SteamPath.Text = steam.PathLabel;
            SteamAccount.Text = steam.AccountLabel;
            SteamSync.Text = steam.Connected ? steam.Status : "";
            Scan.IsEnabled = !steam.Scanning;
            if (keyAccount != steam.SteamId)
            {
                keyAccount = steam.SteamId;
                ApiKey.Password = "";
                KeyResult.Visibility = Visibility.Collapsed;
            }
            KeyResult.Text = steam.ApiStatus ?? "";
            KeyResult.Visibility = steam.ApiStatus == null ? Visibility.Collapsed : Visibility.Visible;
            UpdateKeyControls();
        }
        void InitializeSteam()
        {
            FindName(nameof(SteamSectionDetails));
            SteamSection.Opening -= InitializeSteam;
            ApiKey.PasswordChanged += (_, _) => UpdateKeyControls();
            Scan.Click += async (_, _) => await library.ScanAsync();
            library.Steam.PropertyChanged += (_, _) => RefreshSteam();
            RefreshSteam();
        }
        SteamSection.Opening += InitializeSteam;
        ConfigurePending(Updates, "更新", "\uE895", "启动时检查更新", "更新渠道", "手动检查更新");

    }

    private ulong? keyAccount;
    private bool checking;

    private void UpdateKeyControls()
    {
        var saved = keyAccount is ulong id && SteamWebApi.HasKey(id);
        var entered = ApiKey.Password.Length > 0;
        ApiKey.PlaceholderText = keyAccount == null ? "请先登录 Steam 并重新扫描" :
            saved ? "已加密保存，输入新密钥可替换" : "输入密钥";
        ApiKey.IsEnabled = keyAccount != null && !checking;
        CheckKey.IsEnabled = ApiKey.IsEnabled && (saved || entered);
        CheckKey.Content = checking ? "验证中…" : saved && !entered ? "验证" : "确认";
        RemoveKey.Visibility = saved ? Visibility.Visible : Visibility.Collapsed;
        RemoveKey.IsEnabled = !checking;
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

    private async void VerifyKey(object sender, RoutedEventArgs e)
    {
        if (checking || keyAccount is not ulong id) return;
        if (SteamSession.Current().SteamId != id)
        {
            Model.Notify("Steam 账号已变化，请重新扫描。", InfoBarSeverity.Warning);
            return;
        }
        var input = ApiKey.Password.Trim();
        if (ApiKey.Password.Length > 0 && (input.Length != 32 || !input.All(char.IsAsciiHexDigit)))
        {
            library.Steam.EnableKey(id, false);
            await library.ScanAsync();
            Model.Notify("请输入 32 位十六进制密钥。", InfoBarSeverity.Warning);
            return;
        }
        checking = true;
        KeyResult.Visibility = Visibility.Collapsed;
        UpdateKeyControls();
        try
        {
            await SteamWebApi.CheckAsync(id, input, key => SteamKeyConfirmation.ShowAsync(XamlRoot, id, key));
            if (keyAccount != id || SteamSession.Current().SteamId != id) return;
            ApiKey.Password = "";
            library.Steam.EnableKey(id, true);
            await library.ScanAsync();
            if (keyAccount != id || SteamSession.Current().SteamId != id) return;
            Model.Notify(input.Length == 0 ? "Steam 密钥验证通过。" : "Steam 密钥已验证并加密保存。");
        }
        catch (Exception ex)
        {
            library.Steam.EnableKey(id, false);
            await library.ScanAsync();
            // 仅显示固定提示，不把密钥、请求或响应写进诊断日志。
            Model.Notify(ex switch
            {
                InvalidDataException => "密钥与当前账号不一致或无法确认归属，已切回本地数据。",
                InvalidOperationException or TimeoutException => "无法完成 Steam 页面核对，请检查 WebView2 和网络连接。",
                HttpRequestException { StatusCode: System.Net.HttpStatusCode.Forbidden or System.Net.HttpStatusCode.Unauthorized }
                    => "Steam 拒绝了请求，请检查密钥是否有效。",
                HttpRequestException or OperationCanceledException => "验证中断，请检查网络和当前 Steam 账号。",
                System.Text.Json.JsonException => "Steam 返回的账号数据无法识别。",
                _ => "无法读取或保存密钥，请检查 Windows 用户和存储权限。"
            }, InfoBarSeverity.Error);
        }
        finally
        {
            checking = false;
            UpdateKeyControls();
        }
    }

    private async void ForgetKey(object sender, RoutedEventArgs e)
    {
        if (checking || keyAccount is not ulong id) return;
        try
        {
            SteamWebApi.Remove(id);
            library.Steam.EnableKey(id, false);
            ApiKey.Password = "";
            KeyResult.Visibility = Visibility.Collapsed;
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

    private void UpdateUsage()
    {
        try
        {
            var (count, bytes) = CoverService.Usage();
            CacheSize.Text = bytes switch
            {
                0 => "0 B",
                < 1024 => $"{bytes} B",
                < 1048576 => $"{bytes / 1024d:0.#} KB",
                _ => $"{bytes / 1048576d:0.#} MB"
            };
            CacheHint.Text = $"{count} 个文件，清理后将在浏览游戏时重新下载。";
            ClearButton.IsEnabled = true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            CacheSize.Text = "";
            CacheHint.Text = "无法读取缓存目录，请检查访问权限。";
            ClearButton.IsEnabled = false;
        }
    }

    private async void ClearCache(object sender, RoutedEventArgs e)
    {
        ClearButton.IsEnabled = false;
        try
        {
            await covers.ClearAsync();
            Model.Notify("已清理游戏封面，离线游戏目录已保留。");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Model.Notify("部分封面无法清理，请检查文件占用或目录权限。", InfoBarSeverity.Warning);
        }
        finally { UpdateUsage(); }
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
        if (changes.Count == 0)
        {
            Model.Notify("当前已是默认设置。", InfoBarSeverity.Informational);
            return;
        }

        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot, RequestedTheme = ActualTheme,
            Title = "恢复默认设置？",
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
        section.Opening += () =>
        {
            if (section.Body != null) return;
            var list = new StackPanel { Spacing = 12, Margin = new Thickness(38, 0, 0, 0), Padding = new Thickness(0, 12, 0, 12) };
            foreach (var item in items) list.Children.Add(new TextBlock { Text = item, Opacity = .72 });
            section.Body = list;
        };
    }
}
