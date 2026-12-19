using System.Numerics;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Hosting;
using Windows.UI.ViewManagement;

namespace KairosoftGameToolbox.Views;

internal static class Motion
{
    private static readonly UISettings Preferences = new();
    public static bool Enabled => Preferences.AnimationsEnabled;

    // 位移和缩放交给合成器，动画不参与布局，也不阻塞下一次输入。
    private static CompositionEasingFunction Ease(Compositor compositor) =>
        compositor.CreateCubicBezierEasingFunction(new(.2f, .78f), new(.24f, 1));

    private static void Fade(Visual visual, float? from, float to, int ms)
    {
        var animation = visual.Compositor.CreateScalarKeyFrameAnimation();
        animation.Duration = TimeSpan.FromMilliseconds(ms);
        if (from.HasValue) animation.InsertKeyFrame(0, from.Value);
        animation.InsertKeyFrame(1, to, Ease(visual.Compositor));
        visual.StartAnimation(nameof(Visual.Opacity), animation);
    }

    private static void Scale(Visual visual, float? from, float to, int ms)
    {
        var animation = visual.Compositor.CreateVector3KeyFrameAnimation();
        animation.Duration = TimeSpan.FromMilliseconds(ms);
        if (from.HasValue) animation.InsertKeyFrame(0, new Vector3(from.Value, from.Value, 1));
        animation.InsertKeyFrame(1, new Vector3(to, to, 1), Ease(visual.Compositor));
        visual.StartAnimation(nameof(Visual.Scale), animation);
    }

    public static void Enter(UIElement element, float y = 12, int ms = 300, float opacity = .32f)
    {
        if (!Enabled) return;
        var visual = ElementCompositionPreview.GetElementVisual(element);
        Fade(visual, opacity, 1, ms * 2 / 3);
        if (y == 0) return;
        var move = visual.Compositor.CreateVector3KeyFrameAnimation();
        move.Target = nameof(UIElement.Translation);
        move.Duration = TimeSpan.FromMilliseconds(ms);
        move.InsertKeyFrame(0, new Vector3(0, y, 0));
        move.InsertKeyFrame(1, Vector3.Zero, Ease(visual.Compositor));
        element.StartAnimation(move);
    }

    public static void Swap(FrameworkElement list, FrameworkElement page, Vector3 origin, bool opening, Action finished)
    {
        var back = ElementCompositionPreview.GetElementVisual(list);
        if (!Enabled)
        {
            back.StopAnimation(nameof(Visual.Opacity));
            back.StopAnimation(nameof(Visual.Scale));
            back.Opacity = 1;
            back.Scale = Vector3.One;
            finished();
            return;
        }
        var front = ElementCompositionPreview.GetElementVisual(page);
        front.CenterPoint = origin;
        back.CenterPoint = new(list.ActualSize.X / 2, list.ActualSize.Y / 2, 0);
        var batch = front.Compositor.CreateScopedBatch(CompositionBatchTypes.Animation);
        if (opening)
        {
            Fade(back, null, 0, 160);
            Scale(back, null, .97f, 200);
            Fade(front, 0, 1, 210);
            Scale(front, .90f, 1, 370);
        }
        else
        {
            Fade(front, null, 0, 145);
            Scale(front, null, .92f, 215);
            Fade(back, null, 1, 200);
            Scale(back, null, 1, 305);
        }
        batch.Completed += (_, _) => finished();
        batch.End();
    }

    public static void Feedback(ButtonBase button, FrameworkElement? target = null, float hover = 1.018f)
    {
        var surface = target ?? button;
        void Update(DependencyObject sender, DependencyProperty property)
        {
            var visual = ElementCompositionPreview.GetElementVisual(surface);
            if (!Enabled)
            {
                visual.StopAnimation(nameof(Visual.Scale));
                visual.Scale = Vector3.One;
                return;
            }
            visual.CenterPoint = new(surface.ActualSize.X / 2, surface.ActualSize.Y / 2, 0);
            Scale(visual, null, button.IsPressed ? .968f : button.IsPointerOver ? hover : 1,
                button.IsPressed ? 95 : 235);
        }
        button.RegisterPropertyChangedCallback(ButtonBase.IsPressedProperty, Update);
        button.RegisterPropertyChangedCallback(ButtonBase.IsPointerOverProperty, Update);
    }
}
