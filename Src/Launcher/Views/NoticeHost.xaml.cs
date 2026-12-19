using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Windows.Foundation;

namespace KairosoftGameToolbox.Views;

public sealed partial class NoticeHost : UserControl
{
    private readonly Queue<(string Message, InfoBarSeverity Severity)> waiting = new();

    public NoticeHost() => InitializeComponent();

    public void Show(string message, InfoBarSeverity severity)
    {
        waiting.Enqueue((message, severity));
        Drain();
    }

    private void OnLoaded(object sender, RoutedEventArgs args) => Drain();

    private void Drain()
    {
        while (Stack.IsLoaded && Stack.Children.Count < 3 && waiting.TryDequeue(out var item))
        {
            var bubble = (Grid)((DataTemplate)Resources["Bubble"]).LoadContent();
            var icon = (FontIcon)bubble.FindName("Icon");
            var track = (Border)bubble.FindName("Track");
            ((TextBlock)bubble.FindName("Message")).Text = item.Message;
            var (glyph, brush) = item.Severity switch
            {
                InfoBarSeverity.Success => ("\uE73E", "SystemFillColorSuccessBrush"),
                InfoBarSeverity.Warning => ("\uE7BA", "SystemFillColorCautionBrush"),
                InfoBarSeverity.Error => ("\uEA39", "SystemFillColorCriticalBrush"),
                _ => ("\uE946", "SystemFillColorAttentionBrush")
            };
            icon.Glyph = glyph;
            var mask = new RectangleGeometry();
            var slot = new StackPanel { Clip = mask };
            slot.SizeChanged += (_, e) => mask.Rect = new Rect(0, 0, e.NewSize.Width, e.NewSize.Height);
            slot.Children.Add(bubble);
            Stack.Children.Add(slot);
            icon.Foreground = track.Background = (Brush)Application.Current.Resources[brush];
            bubble.Measure(new Size(Stack.Width, double.PositiveInfinity));
            Play(slot, bubble.DesiredSize.Height, (ScaleTransform)track.RenderTransform);
        }
    }

    private void Play(StackPanel slot, double height, ScaleTransform progress)
    {
        var motion = Motion.Enabled;
        var entry = new Storyboard();
        void Animate(Storyboard sequence, DependencyObject target, string property, double from, double to, int duration)
        {
            var animation = new DoubleAnimation
            {
                From = from, To = to,
                Duration = TimeSpan.FromMilliseconds(duration), EnableDependentAnimation = true
            };
            if (target != progress) animation.EasingFunction = new CubicEase
                { EasingMode = to == 0 ? EasingMode.EaseInOut : EasingMode.EaseOut };
            Storyboard.SetTarget(animation, target);
            Storyboard.SetTargetProperty(animation, property);
            sequence.Children.Add(animation);
        }

        // 容器从底边向上展开，已有气泡随布局一起移动。每条消息独立计时。
        if (motion)
        {
            Motion.Enter(slot.Children[0], 9, 325, .7f);
            Animate(entry, slot, "Height", 0, height, 310);
            Animate(entry, slot, "Opacity", 0, 1, 200);
        }
        Animate(entry, progress, "ScaleX", 1, 0, 6000);
        entry.Completed += (_, _) =>
        {
            if (!motion) { Remove(); return; }
            var exit = new Storyboard();
            entry.Stop();
            progress.ScaleX = 0;
            Animate(exit, slot, "Height", height, 0, 220);
            Animate(exit, slot, "Opacity", 1, 0, 150);
            exit.Completed += (_, _) => Remove();
            exit.Begin();
        };
        entry.Begin();

        void Remove()
        {
            Stack.Children.Remove(slot);
            Drain();
        }
    }
}
