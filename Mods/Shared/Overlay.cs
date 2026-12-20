using System.Diagnostics;
using UnityEngine;
using Part = KairoMods.Panel.Part;

namespace KairoMods;

internal sealed class Overlay : IDisposable
{
    private readonly Panel panel;
    private readonly Action save;
    private Surface? surface;
    private bool open, dirty = true;
    private Part held;
    private float centerX = .5f, centerY = .5f, grabX, grabY;
    private readonly Stopwatch animation = new();
    private float from, progress;

    public Overlay(Panel panel, Action save)
    {
        this.panel = panel;
        this.save = save;
    }

    public void Tick()
    {
        if (!Application.isFocused)
        {
            Release();
            return;
        }
        if (Input.GetKeyDown(KeyCode.F1 + (panel.FunctionKey - 1)) && Input.GetKey(KeyCode.LeftAlt) &&
            (Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl))) Toggle();
    }

    private void Toggle()
    {
        Release();
        from = progress;
        open = !open;
        animation.Restart();
    }

    public void Draw()
    {
        if (!open && progress <= 0) return;
        var e = Event.current;
        if (e == null || Screen.width <= 0 || Screen.height <= 0) return;
        float t = Math.Min(1, (float)animation.Elapsed.TotalMilliseconds / (open ? 215 : 145));
        progress = from + ((open ? 1 : 0) - from) * (1 - (1-t)*(1-t)*(1-t));
        if (progress <= 0) return;

        float sw = Screen.width, sh = Screen.height;
        float fit = Math.Min(sw / Panel.Width, sh / Panel.Height);
        float scale = Math.Min(fit, Math.Clamp(sh / 900, 1, 2) * panel.Zoom / 100f);
        float w = Panel.Width * scale, h = Panel.Height * scale;
        float cx = Math.Clamp(centerX * sw, w/2, Math.Max(w/2, sw-w/2));
        float cy = Math.Clamp(centerY * sh, h/2, Math.Max(h/2, sh-h/2));
        scale *= .91f + .09f * progress;
        float left = cx - Panel.Width * scale/2, top = cy - Panel.Height * scale/2;
        float x = (e.mousePosition.x-left)/scale, y = (e.mousePosition.y-top)/scale;
        bool inside = x is >= 10 and <= 566 && y is >= 10 and <= 386;
        Part hit = inside ? Panel.Hit(x,y) : Part.None;
        if (panel.Hover != hit) { panel.Hover = hit; dirty = true; }

        if (e.type == EventType.Repaint)
        {
            surface ??= new Surface(Panel.Width, Panel.Height, 2);
            if (dirty) { panel.Paint(surface); dirty = false; }
            GUI.DrawTexture(new Rect(left, top, Panel.Width*scale, Panel.Height*scale),
                surface.Texture, ScaleMode.StretchToFill, true, 0,
                new Color(1,1,1,progress*panel.Opacity/100f), 0, 0);
            return;
        }

        if (!open || !Application.isFocused || (!inside && held == Part.None)) return;
        switch (e.type)
        {
            case EventType.MouseDown:
                if (Input.GetMouseButton(0) || Input.GetMouseButtonDown(0))
                {
                    held = hit;
                    grabX = e.mousePosition.x-cx;
                    grabY = e.mousePosition.y-cy;
                    if (held == Part.Opacity) Slide(x);
                }
                break;
            case EventType.MouseDrag:
                if (held == Part.Drag)
                {
                    centerX = Math.Clamp((e.mousePosition.x-grabX)/sw, 0, 1);
                    centerY = Math.Clamp((e.mousePosition.y-grabY)/sh, 0, 1);
                }
                if (held == Part.Opacity) Slide(x);
                break;
            case EventType.MouseUp:
                if (!Input.GetMouseButton(0) || Input.GetMouseButtonUp(0))
                {
                    if (held == hit) Activate(hit);
                    Release();
                }
                break;
            case EventType.ScrollWheel: break;
            default: return;
        }
        e.Use();
    }

    private void Slide(float x)
    {
        int value = Math.Clamp(60 + (int)MathF.Round((x-276)/4.7f), 60, 100);
        if (value == panel.Opacity) return;
        panel.Opacity = value;
        dirty = true;
    }

    private void Release()
    {
        if (held == Part.Opacity) save();
        held = Part.None;
    }

    private void Activate(Part part)
    {
        switch (part)
        {
            case Part.Close: Toggle(); return;
            case Part.Aqua or Part.Gold or Part.Iris: panel.Theme = part - Part.Aqua; break;
            case Part.Minus: panel.Zoom = Math.Max(70, panel.Zoom-10); break;
            case Part.Plus: panel.Zoom = Math.Min(150, panel.Zoom+10); break;
            case Part.Reset:
                centerX = centerY = .5f;
                panel.Zoom = 100;
                panel.Opacity = 96;
                panel.Theme = 0;
                break;
            default: return;
        }
        dirty = true;
        save();
    }

    public void Dispose() => surface?.Dispose();
}
