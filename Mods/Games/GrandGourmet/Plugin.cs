using BepInEx;
using BepInEx.Unity.IL2CPP;
using UnityEngine;

namespace KairoMods;

[BepInPlugin("snowcup.kairomods.grandgourmet", "海洋盛宴 · 模组面板", "1.0.0")]
[BepInProcess("OPGG.exe")]
public sealed class Plugin : BasePlugin
{
    private Overlay? overlay;
    private OverlayHost? host;

    public override void Load()
    {
        Config.SaveOnConfigSet = false;
        var theme = Config.Bind("Overlay", "Theme", 0);
        var opacity = Config.Bind("Overlay", "Opacity", 96);
        var zoom = Config.Bind("Overlay", "Zoom", 100);
        var panel = new Panel("海洋盛宴", "ONE PIECE  /  GRAND GOURMET")
        {
            Theme = Math.Clamp(theme.Value, 0, 2),
            Opacity = Math.Clamp(opacity.Value, 60, 100),
            Zoom = Math.Clamp(zoom.Value, 70, 150)
        };
        overlay = new Overlay(panel, () =>
        {
            theme.Value = panel.Theme;
            opacity.Value = panel.Opacity;
            zoom.Value = panel.Zoom;
            try { Config.Save(); }
            catch (Exception ex) { Log.LogWarning(ex); }
        });
        OverlayHost.Active = overlay;
        OverlayHost.Report = ex => Log.LogError(ex);
        host = AddComponent<OverlayHost>();
        Log.LogInfo("海洋盛宴模组面板已加载 · F6");
    }

    public override bool Unload()
    {
        OverlayHost.Active = null;
        OverlayHost.Report = null;
        if (host != null) UnityEngine.Object.Destroy(host);
        overlay?.Dispose();
        return true;
    }
}
