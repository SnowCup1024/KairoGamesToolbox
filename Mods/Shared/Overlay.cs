using System.Diagnostics;
using UnityEngine;
using Part = KairoMods.Panel.Part;

namespace KairoMods;

internal sealed class Overlay : IDisposable
{
    private readonly Panel panel;
    private readonly Action save;
    private readonly Action<string> log;
    private MenuShortcut shortcut;
    private bool ticked, awaitingPaint;
    private Surface? surface;
    private bool open, dirty = true;
    private Part held;
    private float offsetX, offsetY, grabX, grabY;
    private float drawnLeft, drawnTop, drawnScale;
    private bool pointerDown, captured;
    private bool releasing;
    private readonly HashSet<KeyCode> heldKeys = new();
    private bool readingKeys;

    private static bool MenuKey(KeyCode key) => key is KeyCode.Escape or KeyCode.Return or KeyCode.KeypadEnter
        or KeyCode.Backspace or KeyCode.Delete or >= KeyCode.Alpha0 and <= KeyCode.Alpha9
        or >= KeyCode.Keypad0 and <= KeyCode.Keypad9;

    public bool BlocksKey(KeyCode key) => !readingKeys && (heldKeys.Contains(key) ||
        (open && (shortcut.Matches(key) || !panel.Minimized && (MenuKey(key) || MenuShortcut.SelectAll(key)))));

    private void PollShortcut()
    {
        // Read physical keys for the overlay without filtering its own shortcut.
        readingKeys = true;
        try
        {
            if (heldKeys.Count > 0) heldKeys.RemoveWhere(Released);
            if (shortcut.Pressed()) Toggle();
        }
        finally { readingKeys = false; }

        static bool Released(KeyCode key) => !Input.GetKey(key) && !Input.GetKeyUp(key);
    }

    // Both input paths use the last painted bounds. A drag belongs to the
    // surface where it began, including the frame the button is released.
    public bool BlocksPointer()
    {
        if (!Application.isFocused) return false;
        if (!open && !pointerDown && !releasing) return false;
        bool down = Input.GetMouseButton(0) || Input.GetMouseButton(1) || Input.GetMouseButton(2);
        if (pointerDown || releasing)
        {
            if (pointerDown && down) return captured;
            pointerDown = false;
            releasing = Input.GetMouseButtonUp(0) || Input.GetMouseButtonUp(1) || Input.GetMouseButtonUp(2);
            if (releasing) return captured;
        }
        if (!open || drawnScale <= 0) return false;
        var mouse = Input.mousePosition;
        bool inside = panel.Hit((mouse.x-drawnLeft)/drawnScale,
            (Screen.height-mouse.y-drawnTop)/drawnScale) != Part.None;
        if (down)
        {
            pointerDown = true;
            captured = inside;
        }
        return inside;
    }
    private readonly Stopwatch animation = new();
    private float from, progress, displayZoom;
    private long lastPaint, resizeAfter;
    private int requestedWidth, requestedHeight;

    // Keep a single texture during zoom and live window resizing. At rest each
    // bitmap pixel maps to exactly one screen pixel, even at fractional zoom.
    private void SizeSurface(float targetScale)
    {
        int width = Math.Max(1, (int)MathF.Round(Panel.Width*targetScale));
        int height = Math.Max(1, (int)MathF.Round(Panel.Height*targetScale));
        if (requestedWidth != width || requestedHeight != height)
        {
            requestedWidth = width;
            requestedHeight = height;
            resizeAfter = Environment.TickCount64 + 140;
        }
        if (surface != null)
        {
            if (surface.Width == width && surface.Height == height) return;
            if (!awaitingPaint && (displayZoom != panel.Zoom || Environment.TickCount64 < resizeAfter)) return;
        }
        var old = surface;
        surface = new Surface(width, height);
        old?.Dispose();
        dirty = true;
    }

    public Overlay(Panel panel, Action<string> log, Action save)
    {
        this.panel = panel;
        this.save = save;
        this.log = log;
        shortcut = new MenuShortcut(panel.Binding, log);
    }

    public void Tick()
    {
        if (!Application.isFocused)
        {
            held = Part.None;
            pointerDown = captured = false;
            releasing = false;
            ticked = false;
            heldKeys.Clear();
            if (panel.Typing) { panel.Cancel(); dirty = true; }
            return;
        }
        if (!ticked)
        {
            ticked = true;
            var binding = MenuShortcut.Read(log);
            if (binding != panel.Binding)
            {
                shortcut = new MenuShortcut(binding, log);
                panel.Binding = binding;
                dirty = true;
            }
            log($"菜单快捷键监听已就绪 · {panel.Shortcut}");
        }
        if (panel.Tick(open)) dirty = true;
        if (open || pointerDown || releasing) BlocksPointer();
        PollShortcut();
    }

    private void Toggle()
    {
        held = Part.None;
        if (Input.GetKey(shortcut.Key)) heldKeys.Add(shortcut.Key);
        from = progress;
        open = !open;
        panel.Cancel();
        if (open)
        {
            panel.Minimized = false;
            drawnScale = 0;
            panel.Tick(true);
        }
        dirty = true;
        awaitingPaint = open;
        log(open ? "菜单打开请求" : "菜单已关闭");
        if (open) displayZoom = panel.Zoom;
        animation.Restart();
    }

    public void Draw()
    {
        var e = Event.current;
        if (e == null) return;
        if ((e.type == EventType.KeyDown || e.type == EventType.Repaint) && shortcut.Pressed(e))
        {
            Toggle();
            if (e.type == EventType.KeyDown) { heldKeys.Add(e.keyCode); e.Use(); return; }
        }
        if (Application.isFocused && e.type is EventType.KeyDown or EventType.KeyUp)
        {
            var key = e.keyCode;
            if (!BlocksKey(key) && !(open && !panel.Minimized && (key == KeyCode.A && e.control ||
                key == KeyCode.None && e.character is (>= '0' and <= '9') or '\r' or '\n' or '\b'))) return;
            if (e.type == EventType.KeyDown && key != KeyCode.None)
            {
                heldKeys.Add(key);
                if (open && panel.Typing)
                {
                    panel.Key(key, e.control);
                    dirty = true;
                }
            }
            e.Use();
            return;
        }
        if ((!open && progress <= 0) || Screen.width <= 0 || Screen.height <= 0) return;
        bool repaint = e.type == EventType.Repaint;
        float sw = Screen.width, sh = Screen.height;
        float fit = Math.Min(sw / Panel.Width, sh / Panel.Height);
        float baseScale = Math.Clamp(sh / 900, 1, 2) / 100f;
        if (repaint)
        {
            SizeSurface(Math.Min(fit, baseScale * panel.Zoom));
            if (awaitingPaint && from == 0) animation.Restart();
        }
        float t = Math.Clamp(((float)animation.Elapsed.TotalMilliseconds + 8) / (open ? 320 : 210),0,1);
        float eased = t*t*(3-2*t);
        progress = from + ((open ? 1 : 0) - from) * eased;
        if (progress <= 0) return;

        if (repaint)
        {
            long now = Stopwatch.GetTimestamp();
            float seconds = Math.Clamp((now-lastPaint)/(float)Stopwatch.Frequency,0,.05f);
            lastPaint = now;
            dirty |= panel.Animate(seconds);
            displayZoom += (panel.Zoom-displayZoom)*(1-MathF.Exp(-20*seconds));
            if (Math.Abs(displayZoom-panel.Zoom) < .05f) displayZoom = panel.Zoom;
        }
        float scale = Math.Min(fit, baseScale * displayZoom);
        float w = Panel.Width * scale, h = panel.VisibleHeight * scale;
        float left = Math.Clamp(10*scale + offsetX*sw, 0, Math.Max(0, sw-w));
        float top = Math.Clamp(10*scale + offsetY*sh, 0, Math.Max(0, sh-h));
        if (progress == 1)
        {
            left = MathF.Round(left);
            top = MathF.Round(top);
        }
        if (!repaint && drawnScale <= 0) return;
        float hitScale = repaint ? scale : drawnScale;
        float x = (e.mousePosition.x - (repaint ? left : drawnLeft)) / hitScale;
        float y = (e.mousePosition.y - (repaint ? top : drawnTop)) / hitScale;
        Part hit = panel.Hit(x, y);
        if (panel.Hover != hit) { panel.Hover = hit; dirty = true; }

        if (repaint)
        {
            drawnLeft = left;
            drawnTop = top;
            drawnScale = scale;
            if (dirty) { panel.Paint(surface!); dirty = false; }
            GUI.DrawTexture(new Rect(left, top, MathF.Round(Panel.Width*scale), MathF.Round(Panel.Height*scale)),
                surface!.Texture, ScaleMode.StretchToFill, true, 0,
                new Color(1,1,1,progress*.9f), 0, 0);
            if (awaitingPaint)
            {
                awaitingPaint = false;
                log("菜单首帧已提交绘制");
            }
            return;
        }

        if (!open || !Application.isFocused) return;
        switch (e.type)
        {
            case EventType.MouseDown:
                if (hit == Part.None)
                {
                    if (panel.Typing) { panel.Cancel(); dirty = true; }
                    return;
                }
                pointerDown = captured = true;
                if (Input.GetMouseButtonDown(0) || Input.GetMouseButton(0))
                {
                    held = hit;
                    grabX = x;
                    grabY = y;
                }
                break;
            case EventType.MouseDrag:
                if (held == Part.None) return;
                if (held == Part.Drag)
                {
                    offsetX = (e.mousePosition.x - (grabX+10)*scale)/sw;
                    offsetY = (e.mousePosition.y - (grabY+10)*scale)/sh;
                }
                break;
            case EventType.MouseUp:
                if (!Input.GetMouseButtonUp(0) && (held == Part.None || Input.GetMouseButton(0)))
                {
                    if (!BlocksPointer()) return;
                    break;
                }
                if (held == Part.None) return;
                if (held == hit) Activate(hit);
                held = Part.None;
                break;
            case EventType.ScrollWheel:
                if (hit == Part.None) return;
                break;
            default: return;
        }
        e.Use();
    }

    private void Activate(Part part)
    {
        if (panel.Typing && part is Part.Minus or Part.Reset or Part.Plus)
        {
            panel.Cancel();
            dirty = true;
        }
        int previous = panel.Zoom;
        switch (part)
        {
            case Part.Minimize:
                panel.Cancel();
                panel.Minimized = !panel.Minimized;
                dirty = true;
                return;
            case Part.Close: Toggle(); return;
            case Part.Minus: panel.Zoom = Math.Max(70, panel.Zoom-10); break;
            case Part.Plus: panel.Zoom = Math.Min(150, panel.Zoom+10); break;
            case Part.Reset: panel.Zoom = 100; break;
            default:
                panel.Activate(part);
                dirty = true;
                return;
        }
        if (previous == panel.Zoom) return;
        dirty = true;
        save();
    }

    public void Dispose() => surface?.Dispose();
}
