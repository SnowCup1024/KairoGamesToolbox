using KairosoftGameToolbox.Core.Settings;
using KairosoftGameToolbox.Core;
using KairosoftGameToolbox.Services;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace KairosoftGameToolbox.Views;

public sealed record ThemeOption(string Name, ElementTheme Theme, Brush Wallpaper, Brush Frame, Brush Surface, Brush Ink);
public sealed record SettingChange(string Name, string Before, string After);
public sealed record MaterialOption(string Name, string Value, Brush Glass);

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
        var white = new SolidColorBrush(Colors.White);
        var light = new SolidColorBrush(Color.FromArgb(255, 223, 231, 245));
        var dark = new SolidColorBrush(Color.FromArgb(255, 33, 38, 54));
        var slate = new SolidColorBrush(Color.FromArgb(255, 53, 61, 83));
        var options = new ThemeOption[]
        {
            new("跟随系统", ElementTheme.Default, Gradient(0x9FC9FC, 0x534D99), Split(light, dark), Split(white, slate), Split(dark, white)),
            new("浅色", ElementTheme.Light, Gradient(0xD5EFFF, 0x8DAEFF), light, white, slate),
            new("深色", ElementTheme.Dark, Gradient(0x6162A1, 0x1D204D), dark, slate, white)
        };
        Themes.ItemsSource = options;
        Themes.SelectedItem = options.Single(option => option.Theme == Model.Theme);
        Themes.SelectionChanged += (_, _) =>
        {
            if (Themes.SelectedItem is ThemeOption selected) Model.Theme = selected.Theme;
            else Themes.SelectedItem = options.Single(option => option.Theme == Model.Theme);
        };
        var materials = new MaterialOption[]
        {
            new("纯色", "Solid", new SolidColorBrush(Colors.WhiteSmoke)),
            new("云母", "Mica", Gradient(0xDBE9FB, 0xC9C5ED)),
            new("亚克力", "Acrylic", new SolidColorBrush(Color.FromArgb(135, 248, 250, 255)))
        };
        Materials.ItemsSource = materials;
        Materials.SelectedItem = materials.Single(item => item.Value == Model.Backdrop);
        Materials.SelectionChanged += (_, _) =>
        {
            if (Materials.SelectedItem is MaterialOption selected) Model.Backdrop = selected.Value;
            else Materials.SelectedItem = materials.Single(item => item.Value == Model.Backdrop);
            UpdateMaterialHint();
        };
        UpdateMaterialHint();
        ArrangePreview(ThemeRow, Themes);
        ArrangePreview(MaterialRow, Materials);
        Storage.Configure("存储与缓存", "\uEDA2", false);
        Storage.Opening += StorageExpanding;

        AddGroup("游戏库", "\uE7FC", "游戏封面显示方式", "启动时自动扫描", "非 Steam 游戏管理");
        AddGroup("Steam", "\uE839", "Steam 安装路径", "Steam 账号识别", "Steam Web API Key", "重新扫描游戏库");
        AddGroup("更新", "\uE895", "启动时检查更新", "更新渠道", "手动检查更新");

    }

    private void UpdateMaterialHint()
    {
        MaterialHint.Text = Model.Backdrop switch
        {
            "Acrylic" when !Microsoft.UI.Composition.SystemBackdrops.DesktopAcrylicController.IsSupported()
                => "系统不支持亚克力，已自动降级。",
            "Mica" when !Microsoft.UI.Composition.SystemBackdrops.MicaController.IsSupported()
                => "系统不支持云母，已使用纯色。",
            _ => ""
        };
        MaterialHint.Visibility = MaterialHint.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private static void ArrangePreview(Grid row, GridView choices)
    {
        row.SizeChanged += (_, args) =>
        {
            var narrow = args.NewSize.Width < 700;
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
        if (Model.Backdrop != "Acrylic")
            changes.Add(new("窗口材质", Model.Backdrop == "Mica" ? "云母" : "纯色", "亚克力"));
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
        Themes.SelectedIndex = 0;
        Materials.SelectedIndex = 2;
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

    private static LinearGradientBrush Gradient(int from, int to)
    {
        static Color Rgb(int value) => Color.FromArgb(255, (byte)(value >> 16), (byte)(value >> 8), (byte)value);
        return new LinearGradientBrush
        {
            EndPoint = new Windows.Foundation.Point(1, 1),
            GradientStops = { new GradientStop { Color = Rgb(from) }, new GradientStop { Color = Rgb(to), Offset = 1 } }
        };
    }

    private static LinearGradientBrush Split(SolidColorBrush left, SolidColorBrush right) => new()
    {
        EndPoint = new Windows.Foundation.Point(1, 0),
        GradientStops = { new GradientStop { Color = left.Color, Offset = .5 }, new GradientStop { Color = right.Color, Offset = .5 } }
    };
}
