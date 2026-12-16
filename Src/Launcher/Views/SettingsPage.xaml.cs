using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace KairosoftGameToolbox.Views;

public sealed record ThemeOption(string Name, ElementTheme Theme, Brush Wallpaper, Brush Frame, Brush Surface, Brush Ink);
public sealed record SettingsGroup(string Name, string Glyph);

public sealed partial class SettingsPage : UserControl
{
    public ShellViewModel Model { get; }

    public SettingsPage(ShellViewModel model)
    {
        Model = model;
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
        ThemeRow.SizeChanged += (_, args) =>
        {
            var narrow = args.NewSize.Width < 700;
            Grid.SetRow(Themes, narrow ? 1 : 0);
            Grid.SetColumn(Themes, narrow ? 0 : 1);
            Themes.Margin = new Thickness(0, narrow ? 12 : 0, 0, 0);
        };

        AddGroup("游戏库", "\uE7FC", "游戏排序方式", "游戏封面显示方式", "启动时自动扫描", "非 Steam 游戏管理");
        AddGroup("Steam", "\uE839", "Steam 安装路径", "Steam 账号识别", "Steam Web API Key", "重新扫描游戏库");
        AddGroup("更新", "\uE895", "启动时检查更新", "更新渠道", "手动检查更新");
        AddGroup("存储与缓存", "\uEDA2", "打开应用数据目录", "查看封面缓存占用", "清理封面缓存", "恢复默认设置");
    }

    private void AddGroup(string name, string glyph, params string[] items)
    {
        var list = new StackPanel { Spacing = 12, Margin = new Thickness(38, 0, 0, 0) };
        foreach (var item in items) list.Children.Add(new TextBlock { Text = item, Opacity = .72 });
        Groups.Children.Add(new Expander
        {
            Header = new SettingsGroup(name, glyph),
            HeaderTemplate = (DataTemplate)Resources["GroupHeader"],
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Content = list
        });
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
