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
        compositor.CreateCubicBezierEasingFunction(new(.28f, .18f), new(.22f, 1));

    private static void Fade(Visual visual, float? from, float to, int ms, bool late = false)
    {
        var animation = visual.Compositor.CreateScalarKeyFrameAnimation();
        animation.Duration = TimeSpan.FromMilliseconds(ms);
        if (from.HasValue) animation.InsertKeyFrame(0, from.Value);
        var curve = late
            ? visual.Compositor.CreateCubicBezierEasingFunction(new(.54f, 0), new(.72f, .4f))
            : Ease(visual.Compositor);
        animation.InsertKeyFrame(1, to, curve);
        visual.StartAnimation(nameof(Visual.Opacity), animation);
    }

    private static void Scale(Visual visual, float? from, float to, int ms, bool closing = false)
    {
        var animation = visual.Compositor.CreateVector3KeyFrameAnimation();
        animation.Duration = TimeSpan.FromMilliseconds(ms);
        if (from.HasValue) animation.InsertKeyFrame(0, new Vector3(from.Value, from.Value, 1));
        var curve = closing
            ? visual.Compositor.CreateCubicBezierEasingFunction(new(.38f, 0), new(.32f, 1))
            : Ease(visual.Compositor);
        animation.InsertKeyFrame(1, new Vector3(to, to, 1), curve);
        visual.StartAnimation(nameof(Visual.Scale), animation);
    }

    public static void Enter(UIElement element, float y = 12, int ms = 420, float opacity = .32f, float scale = 1)
    {
        if (!Enabled) return;
        var visual = ElementCompositionPreview.GetElementVisual(element);
        Fade(visual, opacity, 1, ms * 4 / 5);
        if (scale != 1)
        {
            visual.CenterPoint = new(element.ActualSize.X / 2, element.ActualSize.Y / 2, 0);
            Scale(visual, scale, 1, ms);
        }
        if (y == 0) return;
        var move = visual.Compositor.CreateVector3KeyFrameAnimation();
        move.Target = nameof(UIElement.Translation);
        move.Duration = TimeSpan.FromMilliseconds(ms);
        move.InsertKeyFrame(0, new Vector3(0, y, 0));
        move.InsertKeyFrame(1, Vector3.Zero, Ease(visual.Compositor));
        element.StartAnimation(move);
    }

    public static ImplicitAnimationCollection CardMovement(UIElement board)
    {
        var compositor = ElementCompositionPreview.GetElementVisual(board).Compositor;
        var move = compositor.CreateVector3KeyFrameAnimation();
        move.Target = nameof(Visual.Offset);
        move.Duration = TimeSpan.FromMilliseconds(425);
        move.InsertExpressionKeyFrame(1, "this.FinalValue",
            compositor.CreateCubicBezierEasingFunction(new(.24f, .08f), new(.2f, 1)));
        var animations = compositor.CreateImplicitAnimationCollection();
        animations[move.Target] = move;
        return animations;
    }

    public static void Swap(FrameworkElement list, FrameworkElement page, FrameworkElement host, Vector2 anchor, float compact, bool opening, Action finished)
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
        // 令缩小后的页面中心落在封面中心。统一缩放保留宽高比，反向时沿相同轨迹返回。
        var size = host.ActualSize;
        var pivot = (anchor - new Vector2(compact * .5f)) / (1 - compact);
        front.CenterPoint = new(size.X * pivot.X, size.Y * pivot.Y, 0);
        if (opening) back.CenterPoint = new(list.ActualSize.X / 2, list.ActualSize.Y / 2, 0);
        var batch = front.Compositor.CreateScopedBatch(CompositionBatchTypes.Animation);
        if (opening)
        {
            Fade(back, null, 0, 340);
            Scale(back, null, .94f, 485);
            Fade(front, 0, 1, 400);
            Scale(front, compact, 1, 620);
        }
        else
        {
            // 从合成器的当前值接续，快速返回时不先跳到全尺寸。
            Scale(front, null, compact, 510, closing: true);
            Fade(front, null, 0, 505, late: true);
            Fade(back, null, 1, 485, late: true);
            Scale(back, null, 1, 540, closing: true);
        }
        batch.Completed += (_, _) => finished();
        batch.End();
    }

    public static void Feedback(ButtonBase button, FrameworkElement? target = null, float hover = 1.035f)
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
            Scale(visual, null, button.IsPressed ? .952f : button.IsPointerOver ? hover : 1,
                button.IsPressed ? 145 : button.IsPointerOver ? 315 : 360);
        }
        button.RegisterPropertyChangedCallback(ButtonBase.IsPressedProperty, Update);
        button.RegisterPropertyChangedCallback(ButtonBase.IsPointerOverProperty, Update);
    }
}
