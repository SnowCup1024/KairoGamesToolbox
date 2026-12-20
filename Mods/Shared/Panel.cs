using KairosoftGameToolbox.Core.Settings;

namespace KairoMods;

internal sealed class Panel
{
    public const int Width = 300, Height = 158;
    private const int Edge = 7, Radius = 18;
    private const uint White = 0xFFF5F5F5, Muted = 0xFFC2C2C2;
    public enum Part { None, Body, Drag, Close, Minus, Reset, Plus }
    public ModShortcut Binding { get; set; }
    public string Shortcut => Binding.ToString();
    public int Zoom = 100;
    public Part Hover;

    public Panel(ModShortcut binding) => Binding = binding;

    public static Part Hit(float x, float y)
    {
        // The shadow and transparent corners belong to the game.
        const float inset = Edge + Radius;
        float dx = x - Math.Clamp(x, inset, Width-inset);
        float dy = y - Math.Clamp(y, inset, Height-inset);
        if (dx*dx + dy*dy > Radius*Radius) return Part.None;
        if (y < 54) return x >= 249 ? Part.Close : Part.Drag;
        if (y is >= 64 and < 96)
        {
            if (x is >= 147 and < 179) return Part.Minus;
            if (x is >= 179 and < 243) return Part.Reset;
            if (x is >= 243 and < 275) return Part.Plus;
        }
        return Part.Body;
    }

    public void Paint(Surface s)
    {
        s.Clear();
        for (int i = 5; i > 0; i--)
            s.Box(Edge-i, Edge+2-i, Width-2*Edge+2*i, Height-2*Edge+2*i, 0x11000000, Radius+i);
        s.Box(7, 7, 286, 144, 0xFF565656, Radius);
        s.Box(8, 8, 284, 142, 0xFF151515, Radius-1);
        s.Box(9, 9, 282, 44, 0xFF292929, Radius-2);
        s.Box(9, 33, 282, 20, 0xFF292929);
        s.Box(9, 53, 282, 1, 0xFF3A3A3A);
        // Three monochrome faders form a reusable settings mark.
        for (int i = 0; i < 3; i++)
        {
            int y = 24 + i*6;
            s.Box(25, y, 18, 1.5f, Muted, .75f);
            s.Box(i == 1 ? 35 : 28, y-2, 4, 5.5f, White, 2);
        }
        s.Text("模组设置菜单", 54, 19, 16, White, true);
        s.Box(250, 16, 29, 29, Hover == Part.Close ? 0xFF585858 : 0xFF383838, 14.5f);
        s.Text("×", 257, 15, 20, White);

        s.Text("界面缩放", 25, 69, 14, White, true);
        s.Box(146, 63, 130, 34, 0xFF454545, 12);
        s.Box(147, 64, 128, 32, 0xFF222222, 11);
        Step(147, Part.Minus, Zoom > 70);
        Step(243, Part.Plus, Zoom < 150);
        if (Hover == Part.Reset) s.Box(180, 66, 62, 28, 0xFF383838, 8);
        s.Text($"{Zoom}%", Zoom < 100 ? 196 : 191, 69, 14, White, true);

        s.Box(25, 106, 250, 1, 0xFF333333);
        s.Text("开关菜单", 25, 118, 13, Muted);
        int right = 275;
        foreach (var key in Shortcut.Split(" + ").Reverse())
        {
            int width = key switch { "Shift" => 43, "Ctrl" => 37, "Alt" => 31, _ => key.Length == 3 ? 37 : 30 };
            right -= width;
            s.Box(right, 116, width, 24, 0xFF484848, 7);
            s.Box(right+1, 117, width-2, 21, 0xFF2A2A2A, 6);
            s.Text(key, right+8, 119, 12, White, true);
            right -= 4;
        }
        s.Upload();

        void Step(int x, Part part, bool enabled)
        {
            uint ink = enabled ? White : 0xFF777777;
            s.Box(x+2, 66, 28, 28, enabled && Hover == part ? 0xFF565656 : 0xFF353535, 9);
            s.Box(x+10, 79, 12, 2, ink, 1);
            if (part == Part.Plus) s.Box(x+15, 74, 2, 12, ink, 1);
        }
    }
}
