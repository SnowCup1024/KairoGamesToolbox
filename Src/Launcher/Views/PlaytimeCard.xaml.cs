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
    private readonly List<(Button Row, TextBlock Time, TextBlock Percent)> rows = [];
    private readonly List<(double Start, double End, int Index)> spans = [];
    private readonly DispatcherTimer animation = new() { Interval = TimeSpan.FromMilliseconds(16) };
    private int selected = -1, hover = -1;
    private bool recent;
    private long started;
    private double[] from = [], target = [];
    private double progress = 1;
    private static readonly (uint A, uint B)[] palette =
    [
        (0x26D3F5, 0x5269FC), (0x9262FA, 0xEE71C2), (0x10B69C, 0x71E2BC),
        (0xFFAF40, 0xFF685B), (0xF85B92, 0xBE4CBD), (0x6CCB46, 0xDFCF42)
    ];

    public PlaytimeCard()
    {
        InitializeComponent();
        animation.Tick += (_, _) =>
        {
            var t = Math.Clamp((Environment.TickCount64 - started) / 480d, 0, 1);
            progress = 1 - Math.Pow(1 - t, 3);
            Draw();
            if (t >= 1) animation.Stop();
        };
        Unloaded += (_, _) => animation.Stop();
    }

    private double? Amount(PlaySource s) => recent ? s.Recent : s.Seconds;
    private static string SourceName(PlaySource s) => s.Directory == null ? "Steam 版" : "本地游戏";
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
        var rebuild = !data.Select(s => s.Directory).SequenceEqual(sources.Select(s => s.Directory));
        data = sources;
        if (rebuild)
        {
            selected = hover = -1;
            Rows.Children.Clear();
            rows.Clear();
            for (int i = 0; i < data.Count; i++) AddRow(i);
        }
        Update(rebuild);
    }

    private void AddRow(int i)
    {
        var s = data[i];
        var grid = new Grid { ColumnSpacing = 10 };
        foreach (var width in new[] { GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto, new GridLength(52) })
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
        var dot = new Ellipse { Width = 11, Height = 11, Fill = new SolidColorBrush(Blend(ColorIndex(i), .45)) };
        grid.Children.Add(dot);
        var info = new StackPanel { Spacing = 2 };
        info.Children.Add(new TextBlock { Text = SourceName(s), FontWeight = Microsoft.UI.Text.FontWeights.SemiBold });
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
            Content = grid, Padding = new Thickness(8, 9, 8, 9), CornerRadius = new CornerRadius(9),
            BorderThickness = new Thickness(0)
        };
        button.Click += (_, _) => Choose(i);
        button.PointerEntered += (_, _) => Highlight(i);
        button.PointerExited += Leave;
        Rows.Children.Add(button);
        rows.Add((button, time, share));
    }

    private void Period(object sender, RoutedEventArgs e)
    {
        recent = ReferenceEquals(sender, Recent);
        All.IsChecked = !recent;
        Recent.IsChecked = recent;
        Update(true);
    }

    private void Update(bool animate)
    {
        from = target.Length == data.Count ? target : new double[data.Count];
        target = data.Select(s => Math.Max(0, Amount(s) ?? 0)).ToArray();
        var total = target.Sum();
        for (int i = 0; i < data.Count; i++)
        {
            var percent = total > 0 ? target[i] / total : 0;
            rows[i].Time.Text = Amount(data[i]) == null ? "暂无数据" : LibraryTile.Duration(target[i]);
            rows[i].Percent.Text = total == 0 || Amount(data[i]) == null ? "" :
                percent is > 0 and < .001 ? "<0.1%" : $"{percent * 100:0.#}%";
        }
        var last = selected < 0 ? data.Max(s => s.Last) : data[selected].Last;
        Footer.Visibility = last == null ? Visibility.Collapsed : Visibility.Visible;
        Last.Text = last?.ToLocalTime().ToString("yyyy-MM-dd HH:mm") ?? "";
        if (animate && new Windows.UI.ViewManagement.UISettings().AnimationsEnabled)
        {
            progress = 0;
            started = Environment.TickCount64;
            animation.Start();
        }
        else { animation.Stop(); progress = 1; }
        Draw();
    }

    private void Choose(int i)
    {
        selected = selected == i ? -1 : i;
        hover = -1;
        Update(false);
    }

    private void Highlight(int i)
    {
        if (hover == i) return;
        hover = i;
        Draw();
    }

    private void Leave(object sender, PointerRoutedEventArgs e) => Highlight(-1);
    private void TapRing(object sender, TappedRoutedEventArgs e) => Choose(Hit(e.GetPosition((UIElement)sender)));
    private void HoverRing(object sender, PointerRoutedEventArgs e) => Highlight(Hit(e.GetCurrentPoint((UIElement)sender).Position));
    private int Hit(Point p)
    {
        var x = p.X - 121;
        var y = p.Y - 121;
        if (x * x + y * y < 88 * 88) return -1;
        var angle = (Math.Atan2(x, -y) + Math.Tau) % Math.Tau;
        foreach (var arc in spans)
            if (angle >= arc.Start && angle < arc.End) return arc.Index;
        return -1;
    }

    private void Draw()
    {
        var focus = hover < 0 ? selected : hover;
        var values = target.Select((v, i) => from[i] + (v - from[i]) * progress).ToArray();
        var sum = values.Sum();
        var seconds = focus < 0 ? sum : values[focus];
        var unknown = focus < 0 ? data.All(s => Amount(s) == null) : Amount(data[focus]) == null;
        Label.Text = focus < 0 ? recent ? "近两周" : "累计游玩" : SourceName(data[focus]);
        Value.Text = unknown ? "暂无数据" : seconds <= 0 ? recent ? "暂无记录" : "尚未游玩" :
            seconds < 60 ? $"{(int)seconds}" : seconds < 3600 ? $"{(int)(seconds / 60)}" : $"{seconds / 3600:0.#}";
        Unit.Text = unknown || seconds <= 0 ? "" : seconds < 60 ? "秒" : seconds < 3600 ? "分钟" : "小时";
        Ring.Children.Clear();
        spans.Clear();
        double pos = 0;
        var sweep = Math.Tau * (from.Sum() == 0 ? progress : target.Sum() == 0 ? 1 - progress : 1);
        for (int i = 0; i < values.Length; i++)
        {
            var color = ColorIndex(i);
            var tint = Blend(color, .45);
            tint.A = (byte)(focus == i ? 36 : 0);
            rows[i].Row.Background = new SolidColorBrush(tint);
            if (values[i] <= 0) continue;
            var length = sweep * values[i] / sum;
            spans.Add((pos, pos + length, i));
            var width = focus == i ? 21 : 17;
            var gap = Math.Min(length * .13, (width + 5) / 202d);
            var rounded = gap >= width / 202d;
            if (!rounded) gap = Math.Min(.018, length * .08);
            var opacity = focus < 0 || focus == i ? 1 : .32;
            Arc(color, pos + gap, length - 2 * gap, width, rounded, opacity);
            pos += length;
        }
    }

    private static Point At(double angle) => new(121 + 101 * Math.Sin(angle), 121 - 101 * Math.Cos(angle));

    private void Arc(int color, double start, double length, double width, bool round, double opacity)
    {
        // 每段不超过四分之一圈，渐变沿圆弧方向连续衔接。
        int count = Math.Max(1, (int)Math.Ceiling(length / (Math.PI / 2)));
        for (int k = 0; k < count; k++)
        {
            var a = (double)k / count;
            var b = (double)(k + 1) / count;
            var p = At(start + length * a);
            var q = At(start + length * b);
            var figure = new PathFigure { StartPoint = p, IsClosed = false };
            figure.Segments.Add(new ArcSegment { Point = q, Size = new Size(101, 101), SweepDirection = SweepDirection.Clockwise });
            var geometry = new PathGeometry();
            geometry.Figures.Add(figure);
            var brush = new LinearGradientBrush { MappingMode = BrushMappingMode.Absolute, StartPoint = p, EndPoint = q };
            brush.GradientStops.Add(new GradientStop { Offset = 0, Color = Blend(color, a) });
            brush.GradientStops.Add(new GradientStop { Offset = 1, Color = Blend(color, b) });
            Ring.Children.Add(new Microsoft.UI.Xaml.Shapes.Path
            {
                Data = geometry, Stroke = brush, StrokeThickness = width, Opacity = opacity,
                StrokeStartLineCap = round && k == 0 ? PenLineCap.Round : PenLineCap.Flat,
                StrokeEndLineCap = round && k == count - 1 ? PenLineCap.Round : PenLineCap.Flat
            });
        }
    }
}
