using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;
using Windows.UI;

namespace KairosoftGameToolbox.Views;

public sealed partial class AppearancePicker : UserControl
{
    private string[] names = [];
    private int selected;
    private int manual = 1;
    private Action<int>? choose;

    public AppearancePicker() => InitializeComponent();

    public void Configure(bool material, Action<int> onChoice)
    {
        choose = onChoice;
        AutomaticLabel.Text = material ? "推荐搭配" : "跟随系统";
        AutomationProperties.SetName(Automatic, AutomaticLabel.Text);
        SystemTint.Visibility = material ? Visibility.Collapsed : Visibility.Visible;
        MenuSample.Visibility = material ? Visibility.Visible : Visibility.Collapsed;
        var hint = material ? "主窗口使用云母，弹出菜单使用亚克力。不支持云母时使用纯色。" : "随 Windows 应用主题切换";
        ToolTipService.SetToolTip(Automatic, hint);

        names = material ? ["纯色", "云母", "亚克力"] : ["浅色", "深色"];
        ThemeInk.Visibility = material ? Visibility.Collapsed : Visibility.Visible;
        var width = 216 / names.Length;
        for (var i = 0; i < names.Length; i++) DrawSlice(i, width, material);
    }

    private static SolidColorBrush Brush(uint rgb, byte alpha = 255) =>
        new(Color.FromArgb(alpha, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb));

    private void DrawSlice(int index, int width, bool material)
    {
        var start = index * width;
        var end = start + width;
        var dark = !material && index == 1;
        var fill = material ? index switch
        {
            0 => Brush(0xF6F7FB),
            1 => Brush(0xD1D6F4),
            _ => Brush(0xEFF4FF, 130)
        } : dark ? Brush(0x252D49) : Brush(0xE2EEFF);
        // 斜线仅用于预览，图片和文字共用同一个按钮。
        var region = new Polygon
        {
            Points = new PointCollection
            {
                new(start == 0 ? 0 : start + 9, 0), new(end == 216 ? end : end + 9, 0),
                new(end == 216 ? end : end - 9, 64), new(start == 0 ? 0 : start - 9, 64)
            },
            Fill = fill
        };
        Slices.Children.Add(region);
    }

    private void ChooseAutomatic(object sender, RoutedEventArgs args) => choose?.Invoke(0);

    private int Next => selected == 0 ? manual : selected % names.Length + 1;

    private void CycleOption(object sender, RoutedEventArgs args) => choose?.Invoke(Next);

    public void Select(int index)
    {
        selected = index;
        if (index > 0) manual = index;
        CurrentLabel.Text = index == 0 ? string.Join(" / ", names) : names[index - 1];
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
