using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.UI.ViewManagement;

namespace KairosoftGameToolbox.Views;

internal static class DialogDesign
{
    private static readonly UISettings Colors = new();

    private static SolidColorBrush Accent(byte alpha)
    {
        var color = Colors.GetColorValue(UIColorType.Accent);
        color.A = alpha;
        return new(color);
    }

    internal static StackPanel Heading(string text, string glyph)
    {
        return new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 12,
            Children =
            {
                new Border
                {
                    Width = 38, Height = 38, CornerRadius = new(12), Background = Accent(38),
                    Child = new FontIcon { Glyph = glyph, FontSize = 18 }
                },
                new TextBlock { Text = text, FontSize = 20, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                    VerticalAlignment = VerticalAlignment.Center }
            }
        };
    }

    internal static ContentDialog Create(FrameworkElement owner, string title, string glyph, object body, string action)
    {
        var dialog = new ContentDialog
        {
            XamlRoot = owner.XamlRoot, RequestedTheme = owner.ActualTheme, CornerRadius = new(16),
            Title = Heading(title, glyph), Content = body, PrimaryButtonText = action,
            CloseButtonText = action.Length == 0 ? "关闭" : "取消"
        };
        dialog.Resources["ContentDialogPadding"] = new Thickness(20, 16, 20, 16);
        dialog.Resources["ContentDialogTitleMargin"] = new Thickness(0, 0, 0, 16);
        dialog.Resources["ControlCornerRadius"] = new CornerRadius(9);
        return dialog;
    }

    internal static Border Choice(CheckBox box, ElementTheme theme)
    {
        var idle = new SolidColorBrush(theme == ElementTheme.Dark
            ? Windows.UI.Color.FromArgb(13, 255, 255, 255) : Windows.UI.Color.FromArgb(130, 255, 255, 255));
        var line = new SolidColorBrush(theme == ElementTheme.Dark
            ? Windows.UI.Color.FromArgb(23, 255, 255, 255) : Windows.UI.Color.FromArgb(19, 0, 0, 0));
        var active = Accent(36);
        var edge = Accent(160);
        box.Padding = new Thickness(10, 6, 10, 6);
        box.VerticalContentAlignment = VerticalAlignment.Center;
        var card = new Border
        {
            Child = box, CornerRadius = new(11), BorderThickness = new(1),
            Background = idle, BorderBrush = line
        };
        void Paint()
        {
            card.Background = box.IsChecked == true ? active : idle;
            card.BorderBrush = box.IsChecked == true ? edge : line;
        }
        box.Checked += (_, _) => Paint();
        box.Unchecked += (_, _) => Paint();
        box.PointerEntered += (_, _) => card.BorderBrush = edge;
        box.PointerExited += (_, _) => Paint();
        return card;
    }
}
