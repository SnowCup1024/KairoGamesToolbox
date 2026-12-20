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
    private int releaseFrames;
    public bool BlocksInput => open || releaseFrames > 0;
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
            Release();
            ticked = false;
            return;
        }
        if (!ticked)
        {
            ticked = true;
            try
            {
                var binding = MenuShortcut.Read();
                if (binding != panel.Binding)
                {
                    shortcut = new MenuShortcut(binding, log);
                    panel.Binding = binding;
                    dirty = true;
                }
                log($"菜单快捷键监听已就绪 · {panel.Shortcut}");
            }
            catch (Exception ex) { log($"重新读取快捷键失败：{ex.Message}"); }
        }
        // Keep the closing click and key-up out of the game's next input sample.
        if (!open && releaseFrames > 0)
        {
            if (Input.anyKey || Input.touchCount > 0) releaseFrames = 2;
            else releaseFrames--;
        }
        if (shortcut.Pressed()) Toggle();
    }

    private void Toggle()
    {
        Release();
        from = progress;
        open = !open;
        releaseFrames = open ? 0 : 2;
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
        if ((!open && progress <= 0) || Screen.width <= 0 || Screen.height <= 0) return;
        float t = Math.Min(1, (float)animation.Elapsed.TotalMilliseconds / (open ? 215 : 145));
        progress = from + ((open ? 1 : 0) - from) * (1 - (1-t)*(1-t)*(1-t));
        if (progress <= 0) return;

        float sw = Screen.width, sh = Screen.height;
        float fit = Math.Min(sw / Panel.Width, sh / Panel.Height);
        float scale = Math.Min(fit, Math.Clamp(sh / 900, 1, 2) * panel.Zoom / 100f);
        float w = Panel.Width * scale, h = Panel.Height * scale;
        float left = Math.Clamp(10*scale + offsetX*sw, 0, Math.Max(0, sw-w));
        float top = Math.Clamp(10*scale + offsetY*sh, 0, Math.Max(0, sh-h));
        scale *= .96f + .04f * progress;
        float x = (e.mousePosition.x-left)/scale, y = (e.mousePosition.y-top)/scale;
        Part hit = Panel.Hit(x,y);
        if (panel.Hover != hit) { panel.Hover = hit; dirty = true; }

        if (e.type == EventType.Repaint)
        {
            surface ??= new Surface(Panel.Width, Panel.Height, 2);
            if (dirty) { panel.Paint(surface); dirty = false; }
            GUI.DrawTexture(new Rect(left, top, Panel.Width*scale, Panel.Height*scale),
                surface.Texture, ScaleMode.StretchToFill, true, 0,
                new Color(1,1,1,progress*panel.Opacity/100f), 0, 0);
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
                if (Input.GetMouseButton(0) || Input.GetMouseButtonDown(0))
                {
                    held = hit;
                    grabX = x;
                    grabY = y;
                    if (held == Part.Opacity) Slide(x);
                }
                break;
            case EventType.MouseDrag:
                if (held == Part.Drag)
                {
                    offsetX = (e.mousePosition.x - (grabX+10)*scale)/sw;
                    offsetY = (e.mousePosition.y - (grabY+10)*scale)/sh;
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
            case EventType.KeyDown:
            case EventType.KeyUp:
            case EventType.ScrollWheel: break;
            default: return;
        }
        e.Use();
    }

    private void Slide(float x)
    {
        int value = Math.Clamp(60 + (int)MathF.Round((x-Panel.Track)*40/Panel.TrackLength), 60, 100);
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
                offsetX = offsetY = 0;
                panel.Zoom = 100;
                panel.Opacity = 96;
                panel.Theme = 2;
                break;
            default: return;
        }
        dirty = true;
        save();
    }

    public void Dispose() => surface?.Dispose();
}
