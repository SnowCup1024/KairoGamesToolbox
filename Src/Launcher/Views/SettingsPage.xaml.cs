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

    private readonly CoverService covers;

    private readonly Func<WindowBounds> defaultBounds;

    public SettingsPage(ShellViewModel model, CoverService covers, Func<WindowBounds> defaultBounds)
    {
        Model = model;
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
            UpdateMaterialHint();
        });
        ShowAppearance();
        ArrangePreview(ThemeRow, Themes);
        ArrangePreview(MaterialRow, Materials);
        Storage.Configure("存储与缓存", "\uEDA2", false);
        Storage.Opening += StorageExpanding;

        AddGroup("游戏库", "\uE7FC", "游戏封面显示方式", "启动时自动扫描", "非 Steam 游戏管理");
        AddGroup("Steam", "\uE839", "Steam 安装路径", "Steam 账号识别", "Steam Web API Key", "重新扫描游戏库");
        AddGroup("更新", "\uE895", "启动时检查更新", "更新渠道", "手动检查更新");

    }

    private static readonly ElementTheme[] ThemeValues = [ElementTheme.Default, ElementTheme.Light, ElementTheme.Dark];
    private static readonly string[] MaterialValues = ["Recommended", "Solid", "Mica", "Acrylic"];

    private void ShowAppearance()
    {
        Themes.Select(Array.IndexOf(ThemeValues, Model.Theme));
        Materials.Select(Array.IndexOf(MaterialValues, Model.Backdrop));
        UpdateMaterialHint();
    }

    private void UpdateMaterialHint()
    {
        MaterialHint.Text = Model.Backdrop switch
        {
            "Acrylic" when !Microsoft.UI.Composition.SystemBackdrops.DesktopAcrylicController.IsSupported()
                => "系统不支持亚克力，已自动降级。",
            "Recommended" or "Mica" when !Microsoft.UI.Composition.SystemBackdrops.MicaController.IsSupported()
                => "系统不支持云母，已使用纯色。",
            "Recommended" => "主窗口使用云母，弹出菜单使用亚克力。",
            "Mica" => "窗口底色随桌面壁纸轻微变化。",
            "Solid" => "窗口使用不透明的纯色背景。",
            _ => "透过窗口可以看到模糊的桌面背景。"
        };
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

    private void Notify(string message, bool error = false)
    {
        StorageMessage.Severity = error ? InfoBarSeverity.Error : InfoBarSeverity.Success;
        StorageMessage.Message = message;
        StorageMessage.Visibility = Visibility.Visible;
        StorageMessage.IsOpen = true;
    }

    private void StorageMessageClosed(InfoBar sender, InfoBarClosedEventArgs args) =>
        sender.Visibility = Visibility.Collapsed;

    private async void OpenFolder(object sender, RoutedEventArgs e)
    {
        try
        {
            Directory.CreateDirectory(AppPaths.Root);
            if (await Windows.System.Launcher.LaunchFolderPathAsync(AppPaths.Root)) return;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException) { }
        Notify("无法打开应用数据目录，请检查访问权限。", true);
    }

    private void StorageExpanding()
    {
        StorageMessage.IsOpen = false;
        UpdateUsage();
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
            Notify("已清理游戏封面，离线游戏目录已保留。");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Notify("部分封面无法清理，请检查文件占用或目录权限。", true);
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
            Notify("当前已是默认设置。");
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
        if (!Model.SaveFailed) Notify("已恢复默认设置。");
    }

    private void AddGroup(string name, string glyph, params string[] items)
    {
        var list = new StackPanel { Spacing = 12, Margin = new Thickness(38, 0, 0, 0) };
        foreach (var item in items) list.Children.Add(new TextBlock { Text = item, Opacity = .72 });
        var section = new SettingsSection { Body = list };
        list.Padding = new Thickness(0, 12, 0, 12);
        section.Configure(name, glyph, true);
        Groups.Children.Add(section);
    }

}
