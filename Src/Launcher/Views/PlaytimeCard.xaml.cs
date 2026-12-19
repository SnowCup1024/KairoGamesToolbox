using System.Runtime.InteropServices.WindowsRuntime;
using KairosoftGameToolbox.Services;
using KairosoftGameToolbox.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;
using Windows.UI;

namespace KairosoftGameToolbox.Views;

public sealed partial class PlaytimeCard : UserControl
{
    private List<PlaySource> data = [];
    private readonly List<(SolidColorBrush Tint, TextBlock Time, TextBlock Percent)> rows = [];
    private readonly List<Slice> arcs = [];
    private int selected = -1, hover = -1;
    private bool recent;
    private long started, focusStarted;
    private bool sweeping, focusing;
    private static readonly (uint A, uint B)[] palette =
    [
        (0x26D3F5, 0x5269FC), (0x9262FA, 0xEE71C2), (0x10B69C, 0x71E2BC),
        (0xFFAF40, 0xFF685B), (0xF85B92, 0xBE4CBD), (0x6CCB46, 0xDFCF42)
    ];

    public PlaytimeCard()
    {
        InitializeComponent();
        Motion.Feedback(All);
        Motion.Feedback(Recent);
        Loaded += (_, _) => StartAnimation();
        Unloaded += (_, _) => CompositionTarget.Rendering -= OnFrame;
    }

    private static Microsoft.UI.Xaml.Media.Imaging.WriteableBitmap? grain;

    internal void SetWash(Brush wash)
    {
        Wash.Background = wash;
        // 共享静态微噪声，打散低透明度渐变中的量化边界，不随圆环动画重绘。
        if (grain == null)
        {
            const int side = 640;
            var pixels = new byte[side * side * 4];
            var random = new Random(91);
            for (int i = 0; i < pixels.Length; i += 4)
            {
                var level = random.Next(-3, 4);
                var value = (byte)Math.Max(0, level);
                pixels[i] = pixels[i + 1] = pixels[i + 2] = value;
                pixels[i + 3] = (byte)Math.Abs(level);
            }
            grain = new Microsoft.UI.Xaml.Media.Imaging.WriteableBitmap(side, side);
            using (var stream = grain.PixelBuffer.AsStream()) stream.Write(pixels);
            grain.Invalidate();
        }
        Dither.ImageSource = grain;
    }

    private double? Amount(PlaySource s) => recent ? s.Recent : s.Seconds;
    private static string SourceName(PlaySource s) => s.Directory == null ? "Steam 版" : s.Alias ?? "本地游戏";
    private int ColorIndex(int i) => data[i].Directory == null ? 0 : 1 + (i - (data[0].Directory == null ? 1 : 0)) % (palette.Length - 1);
    private static Color Blend(int index, double t)
    {
        var (a, b) = palette[index];
        byte Channel(int shift) => (byte)(((a >> shift) & 255) * (1 - t) + ((b >> shift) & 255) * t);
        return Color.FromArgb(255, Channel(16), Channel(8), Channel(0));
    }

    public void Display(List<PlaySource> sources, bool installed)
    {
        Visibility = installed || sources.Any(s => s.Seconds > 0 || s.Last != null || s.Recent > 0)
            ? Visibility.Visible : Visibility.Collapsed;
        if (data.SequenceEqual(sources)) return;
        var rebuild = !data.Select(s => (s.Directory, s.Alias)).SequenceEqual(sources.Select(s => (s.Directory, s.Alias)));
        data = sources;
        if (rebuild)
        {
            selected = hover = -1;
            Rows.Children.Clear();
            rows.Clear();
            arcs.Clear();
            Ring.Children.Clear();
            for (int i = 0; i < data.Count; i++) AddRow(i);
        }
        Update(rebuild);
    }

    private void AddRow(int i)
    {
        var s = data[i];
        var arc = new Slice(ColorIndex(i));
        arcs.Add(arc);
        Ring.Children.Add(arc.Path);
        var tint = new SolidColorBrush(Blend(ColorIndex(i), .45)) { Opacity = 0 };
        var grid = new Grid { ColumnSpacing = 10, Background = tint, CornerRadius = new CornerRadius(9),
            Padding = new Thickness(8, 9, 8, 9) };
        foreach (var width in new[] { GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto, new GridLength(52) })
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
        var dot = new Ellipse { Width = 11, Height = 11, Fill = new SolidColorBrush(Blend(ColorIndex(i), .45)) };
        grid.Children.Add(dot);
        var info = new StackPanel { Spacing = 2 };
        info.Children.Add(new TextBlock { Text = SourceName(s), TextWrapping = TextWrapping.Wrap, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold });
        if (s.Directory != null)
            info.Children.Add(new TextBlock { Text = s.Directory, FontSize = 12, Opacity = .7, TextWrapping = TextWrapping.Wrap });
        Grid.SetColumn(info, 1);
        grid.Children.Add(info);
        var time = new TextBlock { VerticalAlignment = VerticalAlignment.Center, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold };
        var share = new TextBlock { VerticalAlignment = VerticalAlignment.Center, TextAlignment = TextAlignment.Right, Opacity = .72 };
        Grid.SetColumn(time, 2);
        Grid.SetColumn(share, 3);
        grid.Children.Add(time);
        grid.Children.Add(share);
        var button = new Button
        {
            HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Content = grid, Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent), Padding = new Thickness(0), CornerRadius = new CornerRadius(9),
            BorderThickness = new Thickness(0)
        };
        button.Click += (_, _) => Choose(i);
        button.PointerEntered += (_, _) => Highlight(i);
        button.PointerExited += Leave;
        Rows.Children.Add(button);
        rows.Add((tint, time, share));
    }

    private void Period(object sender, RoutedEventArgs e)
    {
        var changed = recent != ReferenceEquals(sender, Recent);
        recent = ReferenceEquals(sender, Recent);
        All.IsChecked = !recent;
        Recent.IsChecked = recent;
        if (!changed) return;
        Motion.Enter(Value, recent ? 10 : -10, 370, .36f, .94f);
        Motion.Enter(Rows, 9, 410, .55f);
        Update(true);
    }

    private void Update(bool animate)
    {
        var target = data.Select(s => Math.Max(0, Amount(s) ?? 0)).ToArray();
        var total = target.Sum();
        SetShares(target, total);
        for (int i = 0; i < data.Count; i++)
        {
            var percent = total > 0 ? target[i] / total : 0;
            rows[i].Time.Text = Amount(data[i]) == null ? "暂无数据" : LibraryTile.Duration(target[i]);
            rows[i].Percent.Text = total == 0 || Amount(data[i]) == null ? "" :
                percent is > 0 and < .001 ? "<0.1%" : $"{percent * 100:0.#}%";
        }
        UpdateLast();
        ShowFocus();
        if (animate) StartAnimation();
        else FinishAnimation();
    }

    private void UpdateLast()
    {
        var last = selected < 0 ? data.Select(s => s.Last).Max() : data[selected].Last;
        Footer.Visibility = last == null ? Visibility.Collapsed : Visibility.Visible;
        Last.Text = last?.ToLocalTime().ToString("yyyy-MM-dd HH:mm") ?? "";
    }

    private void StartAnimation()
    {
        CompositionTarget.Rendering -= OnFrame;
        if (!IsLoaded) return;
        if (!arcs.Any(a => a.Current != a.Share) || !Motion.Enabled)
        {
            FinishAnimation();
            return;
        }
        sweeping = true;
        started = System.Diagnostics.Stopwatch.GetTimestamp();
        CompositionTarget.Rendering += OnFrame;
    }

    private void Choose(int i)
    {
        selected = selected == i ? -1 : i;
        UpdateLast();
        ShowFocus();
    }

    private void Highlight(int i)
    {
        if (hover == i) return;
        hover = i;
        ShowFocus();
        Draw();
    }

    private void Leave(object sender, PointerRoutedEventArgs e) => Highlight(-1);
    private void TapRing(object sender, TappedRoutedEventArgs e) => Choose(Hit(e.GetPosition((UIElement)sender)));
    private void HoverRing(object sender, PointerRoutedEventArgs e) => Highlight(Hit(e.GetCurrentPoint((UIElement)sender).Position));
    private int Hit(Point p)
    {
        var x = p.X - 121;
        var y = p.Y - 121;
        if (x * x + y * y < 88 * 88 || x * x + y * y > 114 * 114) return -1;
        var angle = (Math.Atan2(x, -y) + Math.Tau) % Math.Tau;
        for (var i = 0; i < arcs.Count; i++)
            if (angle >= arcs[i].Start && angle < arcs[i].End) return i;
        return -1;
    }

    private void ShowFocus()
    {
        var focus = hover < 0 ? selected : hover;
        var changed = false;
        foreach (var arc in arcs)
        {
            var target = focus >= 0 && arcs[focus] == arc ? 1d : 0d;
            if (arc.Target == target) continue;
            arc.Target = target;
            changed = true;
        }
        if (changed)
        {
            focusing = IsLoaded && Motion.Enabled;
            foreach (var arc in arcs)
            {
                arc.Initial = arc.Emphasis;
                if (!focusing) arc.Emphasis = arc.Target;
            }
            if (focusing)
            {
                focusStarted = System.Diagnostics.Stopwatch.GetTimestamp();
                CompositionTarget.Rendering -= OnFrame;
                CompositionTarget.Rendering += OnFrame;
            }
            else Draw();
        }
        var seconds = focus < 0 ? data.Sum(s => Amount(s) ?? 0) : Amount(data[focus]) ?? 0;
        var unknown = focus < 0 ? data.All(s => Amount(s) == null) : Amount(data[focus]) == null;
        Label.TextTrimming = TextTrimming.CharacterEllipsis;
        Label.MaxWidth = 154;
        Label.Text = focus < 0 ? recent ? "近两周" : "累计游玩" : SourceName(data[focus]);
        Value.FontSize = unknown || seconds <= 0 ? 21 : 42;
        Value.Text = unknown ? "暂无数据" : seconds <= 0 ? recent ? "暂无记录" : "尚未游玩" :
            seconds < 60 ? $"{(int)seconds}" : seconds < 3600 ? $"{(int)(seconds / 60)}" : $"{seconds / 3600:0.#}";
        Unit.Text = unknown || seconds <= 0 ? "" : seconds < 60 ? "秒" : seconds < 3600 ? "分钟" : "小时";
    }

    private void Draw()
    {
        double highlight = 0;
        foreach (var arc in arcs)
            if (arc.Share > 0) highlight = Math.Max(highlight, arc.Emphasis);
        double pos = 0;
        for (int i = 0; i < arcs.Count; i++)
        {
            var arc = arcs[i];
            var length = Math.Tau * arc.Current;
            rows[i].Tint.Opacity = .16 * arc.Emphasis;
            var width = 17 + 4 * arc.Emphasis;
            arc.Start = pos;
            arc.End = pos += length;
            // 弧长包含两个圆端和间隔。退场的最后几帧同时收细线条。
            var thickness = Math.Min(width, length * 101 * .62);
            var inset = (thickness + Math.Min(5, length * 101 * .14)) / 202;
            arc.Path.Visibility = length > .0001 ? Visibility.Visible : Visibility.Collapsed;
            if (length <= .0001) continue;
            arc.Path.Opacity = 1 - .68 * Math.Max(0, highlight - arc.Emphasis);
            arc.Path.StrokeThickness = thickness;
            arc.Figure.StartPoint = At(arc.Start + inset);
            arc.Segment.Point = At(arc.End - inset);
            arc.Segment.IsLargeArc = length - 2 * inset > Math.PI;
        }
    }

    private static Point At(double angle) => new(121 + 101 * Math.Sin(angle), 121 - 101 * Math.Cos(angle));

    private sealed class Slice
    {
        public double Start, End, From, Current, Share;
        public double Initial, Emphasis, Target;
        public readonly ArcSegment Segment = new() { Size = new Size(101, 101), SweepDirection = SweepDirection.Clockwise };
        public readonly PathFigure Figure = new() { IsClosed = false };
        public readonly Microsoft.UI.Xaml.Shapes.Path Path = new()
        {
            StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
            Stretch = Stretch.None
        };

        public Slice(int color)
        {
            Figure.Segments.Add(Segment);
            var geometry = new PathGeometry();
            geometry.Figures.Add(Figure);
            Path.Data = geometry;
            // 一整段共用同一渐变，避免多段描边的抗锯齿接缝。
            var brush = new LinearGradientBrush { StartPoint = new(.85, .12), EndPoint = new(.15, .88) };
            brush.GradientStops.Add(new GradientStop { Offset = 0, Color = Blend(color, 0) });
            brush.GradientStops.Add(new GradientStop { Offset = 1, Color = Blend(color, 1) });
            Path.Stroke = brush;
        }
    }

    private void SetShares(double[] seconds, double total)
    {
        // 只为图形分配最小弧长。明细、合计和百分比始终使用原始秒数。
        var visible = new List<int>();
        for (int i = 0; i < seconds.Length; i++)
        {
            arcs[i].From = arcs[i].Current;
            arcs[i].Share = 0;
            if (total > 0 && seconds[i] >= total * .005) visible.Add(i);
        }
        if (visible.Count == 0) return;
        visible.Sort((a, b) => seconds[a].CompareTo(seconds[b]));
        var minimum = Math.Min(.065, 1d / visible.Count);
        double space = 1, remaining = visible.Sum(i => seconds[i]);
        foreach (var i in visible)
        {
            var share = Math.Max(minimum, space * seconds[i] / remaining);
            arcs[i].Share = share;
            space -= share;
            remaining -= seconds[i];
        }
    }

    private void OnFrame(object? sender, object args)
    {
        static double Progress(long start, double duration)
        {
            var t = Math.Min(1, System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds / duration);
            return .5 - .5 * Math.Cos(Math.PI * t);
        }
        if (sweeping)
        {
            var p = Progress(started, 810);
            foreach (var arc in arcs)
                arc.Current = p >= 1 ? arc.Share : arc.From + (arc.Share - arc.From) * p;
            sweeping = p < 1;
        }
        if (focusing)
        {
            var p = Progress(focusStarted, 230);
            foreach (var arc in arcs)
                arc.Emphasis = arc.Initial + (arc.Target - arc.Initial) * p;
            focusing = p < 1;
        }
        if (!sweeping && !focusing) CompositionTarget.Rendering -= OnFrame;
        Draw();
    }

    private void FinishAnimation()
    {
        sweeping = false;
        CompositionTarget.Rendering -= OnFrame;
        if (focusing && IsLoaded) CompositionTarget.Rendering += OnFrame;
        foreach (var arc in arcs) arc.Current = arc.Share;
        Draw();
    }
}
