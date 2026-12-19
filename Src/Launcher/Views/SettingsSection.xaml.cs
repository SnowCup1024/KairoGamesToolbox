using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Animation;
using Windows.Foundation;

namespace KairosoftGameToolbox.Views;

public sealed partial class SettingsSection : UserControl
{
    private bool open;
    private Storyboard? motion;
    public event Action<bool>? ExpansionChanged;

    public void ExpandInitially()
    {
        open = true;
        AutomationProperties.SetItemStatus(HeaderButton, "已展开");
        HeaderButton.CornerRadius = new CornerRadius(11, 11, 0, 0);
        Finish();
    }

    public SettingsSection()
    {
        InitializeComponent();
    }

    public UIElement Body { get => Panel.Child; set => Panel.Child = value; }

    public UIElement HeaderIcon { get => CustomIcon.Child; set => CustomIcon.Child = value; }

    public void Configure(string title, string? glyph, bool pending)
    {
        Label.Text = title;
        if (glyph == null) Icon.Visibility = Visibility.Collapsed;
        else Icon.Glyph = glyph;
        Pending.Visibility = pending ? Visibility.Visible : Visibility.Collapsed;
        AutomationProperties.SetName(HeaderButton, title);
        AutomationProperties.SetItemStatus(HeaderButton, "已收起");
    }

    public void ConfigureDirectory(string path, string status, MenuFlyout menu)
    {
        Configure(path, "\uE8B7", false);
        var grid = (Grid)HeaderButton.Content;
        grid.ColumnDefinitions[1].Width = new GridLength(1, GridUnitType.Star);
        grid.ColumnDefinitions[2].Width = GridLength.Auto;
        Label.TextWrapping = TextWrapping.Wrap;
        Pending.Text = status;
        Pending.Visibility = Visibility.Visible;
        Pending.Margin = new Thickness(0, 0, 36, 0);
        Panel.Padding = new Thickness(0);
        menu.Placement = Microsoft.UI.Xaml.Controls.Primitives.FlyoutPlacementMode.BottomEdgeAlignedRight;
        menu.AreOpenCloseAnimationsEnabled = false;
        More.Flyout = menu;
        More.Visibility = Visibility.Visible;
    }

    private void ClipBody(object sender, SizeChangedEventArgs args) =>
        Mask.Rect = new Rect(0, 0, args.NewSize.Width, args.NewSize.Height);

    private void Finish()
    {
        motion?.Stop();
        motion = null;
        if (!open) HeaderButton.CornerRadius = new CornerRadius(11);
        Viewport.Height = open ? double.NaN : 0;
        Viewport.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        Viewport.Opacity = open ? 1 : 0;
        Arrow.Angle = open ? 180 : 0;
    }

    private void Toggle(object sender, RoutedEventArgs args)
    {
        // 反向操作从画面当前的高度和角度接续，避免跳回上一个端点。
        var height = Viewport.Visibility == Visibility.Collapsed ? 0 : Viewport.ActualHeight;
        var opacity = Viewport.Opacity;
        var angle = Arrow.Angle;
        motion?.Stop();
        open = !open;
        ExpansionChanged?.Invoke(open);
        AutomationProperties.SetItemStatus(HeaderButton, open ? "已展开" : "已收起");
        // 标题和内容相接时只保留上圆角，完全收起后再恢复下圆角。
        HeaderButton.CornerRadius = new CornerRadius(11, 11, 0, 0);
        Viewport.Height = height;
        Viewport.Opacity = height == 0 ? 0 : opacity;
        Arrow.Angle = angle;
        Viewport.Visibility = Visibility.Visible;
        Viewport.IsHitTestVisible = open;
        // StackPanel 沿纵向按自然高度测量子项。先固定裁剪窗口，等内容完成布局再读取终点。
        if (open)
        {
            Viewport.UpdateLayout();
            Panel.Measure(new Size(Math.Max(0, ActualWidth - 2), double.PositiveInfinity));
        }
        var target = open ? Math.Max(Panel.DesiredSize.Height, Panel.ActualHeight) : 0;

        if (!Motion.Enabled)
        {
            Finish();
            return;
        }

        var sequence = new Storyboard();
        void Animate(DependencyObject element, string property, double from, double to, int ms)
        {
            var animation = new DoubleAnimation
            {
                From = from, To = to, Duration = TimeSpan.FromMilliseconds(ms),
                EnableDependentAnimation = true,
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
            };
            Storyboard.SetTarget(animation, element);
            Storyboard.SetTargetProperty(animation, property);
            sequence.Children.Add(animation);
        }
        var distance = Math.Abs(target - height);
        var duration = (int)Math.Clamp((open ? 285 : 235) + distance * .36, 250, open ? 525 : 430);
        Animate(Viewport, "Height", height, target, duration);
        Animate(Viewport, "Opacity", height == 0 ? 0 : opacity, open ? 1 : 0, duration);
        Animate(Arrow, "Angle", angle, open ? 180 : 0, duration);
        sequence.Completed += (_, _) => { if (motion == sequence) Finish(); };
        motion = sequence;
        sequence.Begin();
    }
}
