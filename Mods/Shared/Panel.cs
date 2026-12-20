namespace KairoMods;

internal sealed class Panel
{
    public const int Width = 576, Height = 396;
    public enum Part { None, Drag, Close, Aqua, Gold, Iris, Minus, Plus, Opacity, Reset }
    private readonly string title, subtitle;
    public int FunctionKey { get; }
    public string Shortcut { get; }
    public Panel(string title, string subtitle, int functionKey)
    {
        FunctionKey = functionKey;
        Shortcut = $"Ctrl + 左 Alt + F{functionKey}";
        this.title = title;
        this.subtitle = subtitle;
    }

    public int Theme, Zoom = 100, Opacity = 96;
    public Part Hover;
    private const uint White = 0xFFF4F9FF, Muted = 0xFFA5B9CE, Ink = 0xFF101E30;
    private static readonly uint[] Colors = { 0xFF58E4D2, 0xFFFFC565, 0xFFB8A1FF };
    private uint Accent => Colors[Theme];

    public static Part Hit(float x, float y) => (x, y) switch
    {
        (>= 514 and <= 554, >= 20 and <= 60) => Part.Close,
        (_, < 127) => Part.Drag,
        (>= 400 and < 448, >= 161 and < 212) => Part.Aqua,
        (>= 448 and < 496, >= 161 and < 212) => Part.Gold,
        (>= 496 and < 544, >= 161 and < 212) => Part.Iris,
        (>= 393 and < 436, >= 218 and < 268) => Part.Minus,
        (>= 502 and < 544, >= 218 and < 268) => Part.Plus,
        (>= 264 and < 475, >= 274 and < 327) => Part.Opacity,
        (>= 459 and < 553, >= 342 and < 382) => Part.Reset,
        _ => Part.None
    };

    public void Paint(Surface s)
    {
        s.Clear();
        for (int i=8; i>0; i--) s.Box(10-i, 13-i, 556+2*i, 376+2*i, 0x0C000815, 20+i);
        s.Box(10, 10, 556, 376, Ink, 20);
        s.Box(11, 11, 554, 110, 0xFF19354A, 19);
        s.Box(11, 87, 554, 42, 0xFF19354A);
        Sea(s);
        s.Box(34, 31, 10, 10, Accent, 5);
        s.Text("开罗模组", 52, 25, 15, Accent, true);
        s.Text(title, 32, 48, 32, White, true);
        s.Text(subtitle, 35, 93, 12, Muted, true);
        s.Box(517, 23, 34, 34, Hover == Part.Close ? 0xFFBB4957 : 0x66101E30, 12);
        s.Text("×", 526, 23, 23, White);

        s.Text("面板外观", 34, 139, 14, Accent, true);
        s.Box(29, 166, 518, 160, 0xFF1B2D42, 15);
        s.Box(47, 216, 482, 1, 0x18FFFFFF);
        s.Box(47, 271, 482, 1, 0x18FFFFFF);
        s.Text("主题色", 48, 179, 16, White, true);
        s.Text(new[] { "浅海青", "日落金", "鸢尾紫" }[Theme], 139, 181, 14, Muted);
        for (int i=0; i<3; i++)
        {
            int x = 424 + 48*i;
            if (Theme == i || Hover == Part.Aqua + i)
            {
                s.Box(x-17, 174, 34, 34, Theme == i ? Colors[i] : Muted, 17);
                s.Box(x-15, 176, 30, 30, 0xFF1B2D42, 15);
            }
            s.Box(x-11, 180, 22, 22, Colors[i], 11);
            if (Theme == i) s.Box(x-4, 187, 8, 8, Ink, 4);
        }
        s.Text("界面缩放", 48, 232, 16, White, true);
        s.Box(397, 226, 35, 35, Hover == Part.Minus ? Accent : 0xFF30465E, 10);
        s.Box(504, 226, 35, 35, Hover == Part.Plus ? Accent : 0xFF30465E, 10);
        s.Box(408, 243, 13, 2, Hover == Part.Minus ? Ink : White);
        s.Box(515, 243, 13, 2, Hover == Part.Plus ? Ink : White);
        s.Box(521, 237, 2, 14, Hover == Part.Plus ? Ink : White);
        s.Text($"{Zoom}%", Zoom < 100 ? 452 : 446, 232, 16, White, true);
        s.Text("不透明度", 48, 287, 16, White, true);
        float thumb = 276 + (Opacity - 60) * 4.7f;
        s.Box(276, 296, 188, 6, 0xFF395066, 3);
        s.Box(276, 296, thumb-276, 6, Accent, 3);
        if (Hover == Part.Opacity) s.Box(thumb-14, 285, 28, 28, 0x30FFFFFF, 14);
        s.Box(thumb-9, 290, 18, 18, Accent, 9);
        s.Box(thumb-4, 295, 8, 8, Ink, 4);
        s.Text($"{Opacity}%", 489, 287, 16, White, true);
        s.Box(34, 346, 132, 26, 0xFF294056, 6);
        s.Text(Shortcut, 43, 349, 13, White, true);
        s.Text("开关面板    ·    拖动顶部移动", 178, 349, 13, Muted);
        s.Text("恢复默认", 478, 348, 14, Hover == Part.Reset ? White : Accent, true);
        s.Upload();
    }

    private void Sea(Surface s)
    {
        // Small pixel-art harbour, independent of the game's textures.
        s.Box(430, 35, 54, 54, 0xFFFFCE77, 27);
        s.Box(427, 67, 62, 3, 0xFF19354A);
        s.Box(425, 75, 63, 3, 0xFF19354A);
        for (int i=0; i<3; i++)
        {
            int x=263+i*72, y=54-(i%2)*22;
            s.Box(x,y,36,4,0x909ACFDA);
            s.Box(x+8,y-5,16,5,0x909ACFDA);
        }
        for (int i=0; i<17; i++)
        {
            int x = 225 + i*20, y = 86 + (i*7%4)*4;
            s.Box(x,y,20,129-y,0xFF215066);
            s.Box(x,y,20,3,0xFF31728A);
            s.Box(x,110+i*5%14,12,3,0xFF418396);
        }
        string[] boat = {
            "         rrrr        ",
            "         rr          ",
            "        wn           ",
            "       wwn w         ",
            "      wwwn ww        ",
            "     wwwwn www       ",
            "    wwwwwn wwww      ",
            "   wwwwwwn wwwww     ",
            "  aaaaaaan aaaaaa    ",
            "         n       nn  ",
            "nnnnnnnnnnnnnnnnnnnnn",
            " nrrrrrrrrrrrrrrrrrn ",
            "  nnnyynnnyynnnyynn  ",
            "    nnnnnnnnnnnnn    "
        };
        for (int y=0; y<boat.Length; y++)
        for (int x=0; x<boat[y].Length; x++)
        {
            char p=boat[y][x];
            if (p == ' ') continue;
            s.Box(335+x*5, 39+y*5, 5, 5, p switch
            {
                'r' => 0xFFFF805C, 'w' => White, 'a' => Accent, 'y' => 0xFFFFCE77, _ => Ink
            });
        }
        s.Box(326,109,76,4,Accent);
        s.Box(414,109,36,4,Accent);
        s.Box(443,92,32,3,0xFFFFCE77);
        s.Box(452,99,18,3,0xFFFFCE77);
    }
}
