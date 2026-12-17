using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;
using Windows.UI;

namespace KairosoftGameToolbox.Views;

public sealed record WindowPreview(Brush Wallpaper, Brush Frame, Brush Surface, Brush Ink,
    Brush Title, Brush Line, Brush Accent, Visibility Landscape, Visibility Menu);

public sealed partial class AppearancePicker : UserControl
{
    private string[] names = [];
    private bool isMaterial;
    private int selected;
    private int Manual => selected == 0 ? names.Length : selected;
    private Action<int>? choose;

    public AppearancePicker() => InitializeComponent();

    public void Configure(bool material, Action<int> onChoice)
    {
        choose = onChoice;
        AutomaticLabel.Text = material ? "推荐搭配" : "跟随系统";
        AutomationProperties.SetName(Automatic, AutomaticLabel.Text);
        isMaterial = material;
        var hint = material ? "主窗口使用云母，弹出菜单使用亚克力。不支持云母时使用纯色。" : "随 Windows 应用主题切换";
        ToolTipService.SetToolTip(Automatic, hint);

        names = material ? ["纯色", "云母", "亚克力"] : ["浅色", "深色"];
        AutoScene.Content = material ? MaterialScene(0) : ThemeScene(0);
        if (material) ActualThemeChanged += (_, _) =>
        {
            AutoScene.Content = MaterialScene(0);
            ManualScene.Content = MaterialScene(Manual);
        };
    }

    private static Color Rgb(uint rgb, byte alpha = 255) =>
        Color.FromArgb(alpha, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);

    private static SolidColorBrush Brush(uint rgb, byte alpha = 255) => new(Rgb(rgb, alpha));

    private static WindowPreview ThemeScene(int mode)
    {
        // 只有跟随系统同时显示明暗两套配色。手动卡片始终展示完整的单一主题。
        Brush Tone(uint light, uint dark, int x)
        {
            if (mode != 0) return Brush(mode == 2 ? dark : light);
            return new LinearGradientBrush
            {
                MappingMode = BrushMappingMode.Absolute,
                StartPoint = new Point(71 - x, 0),
                EndPoint = new Point(73 - x, 0),
                GradientStops =
                {
                    new GradientStop { Color = Rgb(light), Offset = .5 },
                    new GradientStop { Color = Rgb(dark), Offset = .5 }
                }
            };
        }
        var ink = Brush(mode == 2 ? 0xF4F6FFu : 0x35425Du);
        var text = Tone(0x35425D, 0xF4F6FF, 50);
        return new(Tone(0xB6DCFF, 0x54569E, 0), Tone(0xE1EBFA, 0x202538, 17),
            Tone(0xFFFFFF, 0x353E57, 41), ink, text, text,
            Brush(mode == 2 ? 0xB2C2FFu : 0x687DD6u), Visibility.Collapsed, Visibility.Collapsed);
    }

    private WindowPreview MaterialScene(int mode)
    {
        var dark = ActualTheme == ElementTheme.Dark;
        var ink = Brush(dark ? 0xF1F5FFu : 0x384265u);
        var solid = Brush(dark ? 0x202124u : 0xF5F5F5u);
        Brush frame = mode switch
        {
            1 => solid,
            3 => new AcrylicBrush
            {
                TintColor = dark ? Rgb(0x15192B) : Rgb(0xFFFFFF),
                TintOpacity = .22,
                FallbackColor = solid.Color
            },
            _ => new LinearGradientBrush
            {
                EndPoint = new Point(1, 1),
                GradientStops =
                {
                    new GradientStop { Color = dark ? Rgb(0x283955) : Rgb(0xD3E8FB) },
                    new GradientStop { Color = dark ? Rgb(0x393357) : Rgb(0xCBC7EF), Offset = 1 }
                }
            }
        };
        var surface = Brush(dark ? 0x353640u : 0xFFFFFFu, mode == 1 ? (byte)255 : (byte)150);
        return new((Brush)Resources["Sky"], frame, surface, ink, ink, ink,
            Brush(dark ? 0xB2C2FFu : 0x687DD6u), Visibility.Visible,
            mode == 0 ? Visibility.Visible : Visibility.Collapsed);
    }

    private void ChooseAutomatic(object sender, RoutedEventArgs args) => choose?.Invoke(0);

    private int Next => selected == 0 ? Manual : selected % names.Length + 1;

    private void CycleOption(object sender, RoutedEventArgs args) => choose?.Invoke(Next);

    public void Select(int index)
    {
        selected = index;
        ManualScene.Content = isMaterial ? MaterialScene(Manual) : ThemeScene(Manual);
        CurrentLabel.Text = names[Manual - 1];
        var next = $"切换到{names[Next - 1]}";
        ToolTipService.SetToolTip(Cycle, next);
        AutomationProperties.SetName(Cycle, $"{CurrentLabel.Text}，{next}");
        Highlight(Automatic, index == 0);
        Highlight(Cycle, index > 0);
    }

    private static void Highlight(Button button, bool active)
    {
        if (active) button.Background = Brush(0x808080, 44);
        else button.ClearValue(Control.BackgroundProperty);
        AutomationProperties.SetItemStatus(button, active ? "已选中" : "");
    }
}
