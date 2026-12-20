namespace KairoMods;

internal sealed class Panel
{
    public const int Width = 274, Height = 224, Edge = 5;
    private const int Head = 34, Row = 35;
    public const int Track = 102, TrackLength = 106;
    public enum Part { None, Drag, Close, Aqua, Gold, Iris, Minus, Plus, Opacity, Reset }
    public int FunctionKey { get; }
    public string Shortcut { get; }
    public int Theme, Zoom = 100, Opacity = 96;
    public Part Hover;

    private const uint White = 0xFFF4F4F8, Muted = 0xFFBDBDCB, Ink = 0xFF19191F;
    private static readonly uint[] Colors = { 0xFF5ADBC9, 0xFFFAC163, 0xFFC096FF };
    private uint Accent => Colors[Theme];

    public Panel(int functionKey)
    {
        FunctionKey = functionKey;
        Shortcut = $"Ctrl + 左 Alt + F{functionKey}";
    }

    public static Part Hit(float x, float y)
    {
        if (x < Edge || x >= Width-Edge || y < Edge || y >= Height-Edge) return Part.None;
        if (y < Edge+Head) return x >= 234 ? Part.Close : Part.Drag;
        return (int)((y-Edge-Head)/Row) switch
        {
            0 when x is >= 154 and < 259 => Part.Aqua + (int)((x-154)/35),
            1 when x is >= 154 and < 186 => Part.Minus,
            1 when x is >= 228 and < 260 => Part.Plus,
            2 when x is >= Track-8 and <= Track+TrackLength+8 => Part.Opacity,
            4 when x is >= 16 and <= 258 => Part.Reset,
            _ => Part.None
        };
    }

    public void Paint(Surface s)
    {
        s.Clear();
        s.Box(2, 4, Width-4, Height-4, 0x55000000, 7);
        s.Box(Edge, Edge, Width-2*Edge, Height-2*Edge, Ink, 5);
        s.Box(Edge, Edge, Width-2*Edge, Head, Accent, 5);
        s.Box(Edge, Edge+Head-5, Width-2*Edge, 5, Accent);
        s.Text("界面设置", 17, 11, 15, Ink, true);
        if (Hover == Part.Close) s.Box(239, 9, 25, 25, 0x25000000, 4);
        s.Text("×", 245, 8, 19, Ink, true);

        for (int i=0; i<4; i++)
        {
            int y = Edge + Head + i*Row;
            s.Box(16, y+8, 2, 19, i == 3 ? 0xFF737383 : Accent, 1);
            if (i < 3) s.Box(25, y+Row, 232, 1, 0x10FFFFFF);
        }
        s.Text("主题色", 26, 47, 14, White);
        for (int i=0; i<Colors.Length; i++)
        {
            int x = 171 + i*35;
            if (Theme == i || Hover == Part.Aqua+i)
                s.Box(x-12, 44, 24, 24, Theme == i ? White : Muted, 5);
            s.Box(x-10, 46, 20, 20, Ink, 4);
            s.Box(x-8, 48, 16, 16, Colors[i], 3);
        }

        s.Text("缩放", 26, 82, 14, White);
        Step(158, Part.Minus);
        Step(229, Part.Plus);
        s.Text($"{Zoom}%", Zoom < 100 ? 191 : 187, 82, 14, White, true);
        s.Text("不透明度", 26, 117, 14, White);
        float fill = (Opacity-60)*TrackLength/40f;
        s.Box(Track, 124, TrackLength, 4, 0xFF484853, 2);
        s.Box(Track, 124, fill, 4, Accent, 2);
        s.Box(Track+fill-5, 121, 10, 10, Hover == Part.Opacity ? White : Accent, 3);
        s.Text($"{Opacity}%", Opacity == 100 ? 218 : 226, 117, 14, White, true);
        s.Text("开关菜单", 26, 152, 14, Muted);
        s.Text(Shortcut, 138, 153, 13, Muted, true);
        s.Box(16, 183, 242, 27, Hover == Part.Reset ? 0xFF464650 : 0xFF33333D, 4);
        s.Text("恢复默认", 111, 187, 13, White);
        s.Upload();

        void Step(int x, Part part)
        {
            s.Box(x, 79, 26, 25, Hover == part ? 0xFF51515F : 0xFF373741, 4);
            s.Box(x+7, 91, 12, 2, White);
            if (part == Part.Plus) s.Box(x+12, 86, 2, 12, White);
        }
    }
}
