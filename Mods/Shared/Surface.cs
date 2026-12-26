using System.Runtime.InteropServices;
using UnityEngine;

namespace KairoMods;

// Cache one transparent bitmap. Unity reads rows bottom-up, GDI+ paints top-down.
internal sealed class Surface : IDisposable
{
    private const string Lib = "gdiplus.dll";
    private const int Argb32 = 0x26200A;
    private readonly int bytes;
    private nint token, pixels, image, graphics, brush, family, format;
    private readonly Dictionary<(int, bool), nint> fonts = new();
    internal Texture2D Texture { get; private set; } = null!;

    internal int Width { get; }
    internal int Height { get; }

    internal Surface(int w, int h)
    {
        Width = w;
        Height = h;
        bytes = w * h * 4;
        try
        {
            var startup = new Startup { Version = 1 };
            Check(GdiplusStartup(out token, ref startup, 0));
            pixels = Marshal.AllocHGlobal(bytes);
            Check(GdipCreateBitmapFromScan0(w, h, -w * 4, Argb32, pixels + bytes - w * 4, out image));
            Check(GdipGetImageGraphicsContext(image, out graphics));
            Check(GdipScaleWorldTransform(graphics, w/(float)Panel.Width, h/(float)Panel.Height, 0));
            Check(GdipSetSmoothingMode(graphics, 4));
            Check(GdipSetTextRenderingHint(graphics, 3));
            Check(GdipCreateSolidFill(0, out brush));
            if (GdipCreateFontFamilyFromName("Microsoft YaHei UI", 0, out family) != 0)
                Check(GdipGetGenericFontFamilySansSerif(out family));
            Check(GdipStringFormatGetGenericTypographic(out format));
            Check(GdipSetStringFormatLineAlign(format, 1));
            Texture = new Texture2D(w, h, TextureFormat.BGRA32, false) { hideFlags = HideFlags.HideAndDontSave };
        }
        catch { Dispose(); throw; }
    }

    internal int Bottom = Panel.Height;
    internal void Clip(int top, int height) =>
        Check(GdipSetClipRect(graphics, 0, top, Panel.Width, Math.Clamp(Bottom-top, 0, height), 0));
    internal void ResetClip() => Clip(0, Panel.Height);

    [DllImport(Lib)] private static extern int GdipSetClipRect(nint graphics, float x, float y, float width, float height, int mode);
    [DllImport(Lib)] private static extern int GdipSetStringFormatLineAlign(nint format, int align);
    [DllImport(Lib)] private static extern int GdipSetStringFormatAlign(nint format, int align);

    internal void Clear() => Check(GdipGraphicsClear(graphics, 0));
    internal void Upload()
    {
        Check(GdipFlush(graphics, 1));
        Texture.LoadRawTextureData(pixels, bytes);
        Texture.Apply(false, false);
    }

    internal void Box(float x, float y, float w, float h, uint color, float radius = 0)
    {
        if (w <= 0 || h <= 0) return;
        GdipSetSolidFillColor(brush, color);
        float d = Math.Min(radius * 2, Math.Min(w, h));
        if (d <= 0) { GdipFillRectangle(graphics, brush, x, y, w, h); return; }
        Check(GdipCreatePath(0, out var path));
        try
        {
            GdipAddPathArc(path, x, y, d, d, 180, 90);
            GdipAddPathArc(path, x+w-d, y, d, d, 270, 90);
            GdipAddPathArc(path, x+w-d, y+h-d, d, d, 0, 90);
            GdipAddPathArc(path, x, y+h-d, d, d, 90, 90);
            GdipClosePathFigure(path);
            GdipFillPath(graphics, brush, path);
        }
        finally { GdipDeletePath(path); }
    }

    internal void Text(string value, float x, float y, int size, uint color, bool bold = false, float height = 0, float centerWidth = 0)
    {
        if (!fonts.TryGetValue((size, bold), out var font))
        {
            Check(GdipCreateFont(family, size, bold ? 1 : 0, 2, out font));
            fonts.Add((size, bold), font);
        }
        GdipSetSolidFillColor(brush, color);
        if (height == 0) height = size * 1.55f;
        var bounds = new Bounds(x, y, centerWidth > 0 ? centerWidth : Width + Panel.Width, height);
        Check(GdipSetStringFormatAlign(format, centerWidth > 0 ? 1 : 0));
        Check(GdipDrawString(graphics, value, value.Length, font, ref bounds, format, brush));
    }

    public void Dispose()
    {
        if (Texture != null) UnityEngine.Object.Destroy(Texture);
        foreach (var font in fonts.Values) GdipDeleteFont(font);
        if (format != 0) GdipDeleteStringFormat(format);
        if (family != 0) GdipDeleteFontFamily(family);
        if (brush != 0) GdipDeleteBrush(brush);
        if (graphics != 0) GdipDeleteGraphics(graphics);
        if (image != 0) GdipDisposeImage(image);
        if (pixels != 0) Marshal.FreeHGlobal(pixels);
        if (token != 0) GdiplusShutdown(token);
    }

    private static void Check(int status)
    {
        if (status != 0) throw new InvalidOperationException($"GDI+ status {status}");
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Startup { public uint Version; public nint Callback; public int NoThread, NoCodecs; }
    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct Bounds(float X, float Y, float Width, float Height);

    [DllImport(Lib, ExactSpelling = true)] private static extern int GdiplusStartup(out nint token, ref Startup options, nint output);
    [DllImport(Lib, ExactSpelling = true)] private static extern void GdiplusShutdown(nint token);
    [DllImport(Lib, ExactSpelling = true)] private static extern int GdipCreateBitmapFromScan0(int w, int h, int stride, int format, nint scan, out nint bitmap);
    [DllImport(Lib, ExactSpelling = true)] private static extern int GdipGetImageGraphicsContext(nint bitmap, out nint graphics);
    [DllImport(Lib, ExactSpelling = true)] private static extern int GdipScaleWorldTransform(nint g, float x, float y, int order);
    [DllImport(Lib, ExactSpelling = true)] private static extern int GdipSetSmoothingMode(nint g, int mode);
    [DllImport(Lib, ExactSpelling = true)] private static extern int GdipSetTextRenderingHint(nint g, int hint);
    [DllImport(Lib, ExactSpelling = true)] private static extern int GdipCreateSolidFill(uint color, out nint brush);
    [DllImport(Lib, ExactSpelling = true, CharSet = CharSet.Unicode)] private static extern int GdipCreateFontFamilyFromName(string name, nint collection, out nint family);
    [DllImport(Lib, ExactSpelling = true)] private static extern int GdipGetGenericFontFamilySansSerif(out nint family);
    [DllImport(Lib, ExactSpelling = true)] private static extern int GdipStringFormatGetGenericTypographic(out nint format);
    [DllImport(Lib, ExactSpelling = true)] private static extern int GdipGraphicsClear(nint g, uint color);
    [DllImport(Lib, ExactSpelling = true)] private static extern int GdipFlush(nint g, int mode);
    [DllImport(Lib, ExactSpelling = true)] private static extern int GdipSetSolidFillColor(nint brush, uint color);
    [DllImport(Lib, ExactSpelling = true)] private static extern int GdipFillRectangle(nint g, nint brush, float x, float y, float w, float h);
    [DllImport(Lib, ExactSpelling = true)] private static extern int GdipCreatePath(int mode, out nint path);
    [DllImport(Lib, ExactSpelling = true)] private static extern int GdipAddPathArc(nint path, float x, float y, float w, float h, float start, float sweep);
    [DllImport(Lib, ExactSpelling = true)] private static extern int GdipClosePathFigure(nint path);
    [DllImport(Lib, ExactSpelling = true)] private static extern int GdipFillPath(nint g, nint brush, nint path);
    [DllImport(Lib, ExactSpelling = true)] private static extern int GdipDeletePath(nint path);
    [DllImport(Lib, ExactSpelling = true)] private static extern int GdipCreateFont(nint family, float size, int style, int unit, out nint font);
    [DllImport(Lib, ExactSpelling = true, CharSet = CharSet.Unicode)] private static extern int GdipDrawString(nint g, string text, int length, nint font, ref Bounds rect, nint format, nint brush);
    [DllImport(Lib, ExactSpelling = true)] private static extern int GdipDeleteFont(nint font);
    [DllImport(Lib, ExactSpelling = true)] private static extern int GdipDeleteStringFormat(nint format);
    [DllImport(Lib, ExactSpelling = true)] private static extern int GdipDeleteFontFamily(nint family);
    [DllImport(Lib, ExactSpelling = true)] private static extern int GdipDeleteBrush(nint brush);
    [DllImport(Lib, ExactSpelling = true)] private static extern int GdipDeleteGraphics(nint g);
    [DllImport(Lib, ExactSpelling = true)] private static extern int GdipDisposeImage(nint image);
}
