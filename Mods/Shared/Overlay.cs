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
    private KeyCode submitted;

    public bool BlocksKey(KeyCode key) => open && (panel.Typing ||
        (submitted != KeyCode.None && submitted == key));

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
    private float from, progress;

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
            submitted = KeyCode.None;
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
        if (submitted != KeyCode.None && !Input.GetKey(submitted)) submitted = KeyCode.None;
        if (panel.Tick(open)) dirty = true;
        if (open || pointerDown || releasing) BlocksPointer();
        if (shortcut.Pressed()) Toggle();
    }

    private void Toggle()
    {
        held = Part.None;
        from = progress;
        open = !open;
        panel.Cancel();
        if (open)
        {
            drawnScale = 0;
            panel.Tick(true);
        }
        dirty = true;
        awaitingPaint = open;
        log(open ? "菜单打开请求" : "菜单已关闭");
        animation.Restart();
    }

    public void Draw()
    {
        var e = Event.current;
        if (e == null) return;
        if ((e.type == EventType.KeyDown || e.type == EventType.Repaint) && shortcut.Pressed(e))
        {
            Toggle();
            if (e.type == EventType.KeyDown) { e.Use(); return; }
        }
        if (open && panel.Typing && Application.isFocused && e.type is EventType.KeyDown or EventType.KeyUp)
        {
            if (e.type == EventType.KeyDown)
            {
                var key = e.keyCode;
                panel.Key(key, e.control);
                if (!panel.Typing) submitted = key;
                dirty = true;
            }
            e.Use();
            return;
        }
        if ((!open && progress <= 0) || Screen.width <= 0 || Screen.height <= 0) return;
        float t = Math.Min(1, (float)animation.Elapsed.TotalMilliseconds / (open ? 215 : 145));
        progress = from + ((open ? 1 : 0) - from) * (1 - (1-t)*(1-t)*(1-t));
        if (progress <= 0) return;

        float sw = Screen.width, sh = Screen.height;
        float fit = Math.Min(sw / Panel.Width, sh / Panel.Height);
        float scale = Math.Min(fit, Math.Clamp(sh / 900, 1, 2) * panel.Zoom / 100f);
        float w = Panel.Width * scale, h = panel.VisibleHeight * scale;
        float left = Math.Clamp(10*scale + offsetX*sw, 0, Math.Max(0, sw-w));
        float top = Math.Clamp(10*scale + offsetY*sh, 0, Math.Max(0, sh-h));
        scale *= .96f + .04f * progress;
        bool repaint = e.type == EventType.Repaint;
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
            surface ??= new Surface(Panel.Width, Panel.Height, 2);
            if (dirty) { panel.Paint(surface); dirty = false; }
            GUI.DrawTexture(new Rect(left, top, Panel.Width*scale, Panel.Height*scale),
                surface.Texture, ScaleMode.StretchToFill, true, 0,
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
