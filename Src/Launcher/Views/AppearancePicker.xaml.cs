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
    private int manual = 1;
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
        if (material) ActualThemeChanged += (_, _) => UpdateScenes();
        UpdateScenes();
    }

    private static Color Rgb(uint rgb, byte alpha = 255) =>
        Color.FromArgb(alpha, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);

    private static SolidColorBrush Brush(uint rgb, byte alpha = 255) => new(Rgb(rgb, alpha));

    private static WindowPreview ThemeScene(bool diagonal)
    {
        // 每层用同一条分界线，偏移换算到各自的局部坐标。
        LinearGradientBrush Split(uint light, uint dark, int x, int y)
        {
            double slope = diagonal ? .32 : 0;
            var center = 72 - x + slope * (44 - y);
            return new LinearGradientBrush
            {
                MappingMode = BrushMappingMode.Absolute,
                StartPoint = new Point(center - 1, -slope),
                EndPoint = new Point(center + 1, slope),
                GradientStops =
                {
                    new GradientStop { Color = Rgb(light), Offset = .5 },
                    new GradientStop { Color = Rgb(dark), Offset = .5 }
                }
            };
        }
        var ink = Brush(0x35425D);
        return new(Split(0xB6DCFF, 0x54569E, 0, 0), Split(0xE1EBFA, 0x202538, 17, 13),
            Split(0xFFFFFF, 0x353E57, 41, 29), ink,
            Split(0x35425D, 0xF4F6FF, 50, 39), Split(0x35425D, 0xF4F6FF, 50, 48),
            Brush(0x687DD6), Visibility.Collapsed, Visibility.Collapsed);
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

    private void UpdateScenes()
    {
        AutoScene.Content = isMaterial ? MaterialScene(0) : ThemeScene(false);
        ManualScene.Content = isMaterial ? MaterialScene(manual) : ThemeScene(true);
    }

    private void ChooseAutomatic(object sender, RoutedEventArgs args) => choose?.Invoke(0);

    private int Next => selected == 0 ? manual : selected % names.Length + 1;

    private void CycleOption(object sender, RoutedEventArgs args) => choose?.Invoke(Next);

    public void Select(int index)
    {
        selected = index;
        if (index > 0) manual = index;
        if (isMaterial) ManualScene.Content = MaterialScene(manual);
        CurrentLabel.Text = names[manual - 1];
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
