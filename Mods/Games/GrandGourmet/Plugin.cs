using BepInEx;
using BepInEx.Unity.IL2CPP;
using UnityEngine;
using HarmonyLib;
using kairo.unity.ui;

namespace KairoMods;

[BepInPlugin("snowcup.kairomods.grandgourmet", "海洋盛宴 · 模组面板", PluginVersion.Loader)]
[BepInProcess("OPGG.exe")]
public sealed class Plugin : BasePlugin
{
    private Overlay? overlay;
    private readonly Harmony hooks = new("snowcup.kairomods.grandgourmet");

    public override void Load()
    {
        var key = Config.Bind("Overlay", "FunctionKey", 10, "Ctrl + Left Alt + F1-F12").Value;
        Config.SaveOnConfigSet = false;
        var theme = Config.Bind("Overlay", "Theme", 0);
        var opacity = Config.Bind("Overlay", "Opacity", 96);
        var zoom = Config.Bind("Overlay", "Zoom", 100);
        var panel = new Panel("海洋盛宴", "ONE PIECE  /  GRAND GOURMET", Math.Clamp(key, 1, 12))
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
        // Reuse the game's existing callbacks. No new native IL2CPP class or delegate is registered.
        try
        {
            hooks.Patch(AccessTools.Method(typeof(IApplication), nameof(IApplication.Update)),
                postfix: new HarmonyMethod(typeof(OverlayHost), nameof(OverlayHost.Update)));
            hooks.Patch(AccessTools.Method(typeof(IApplication), nameof(IApplication.OnGUI)),
                postfix: new HarmonyMethod(typeof(OverlayHost), nameof(OverlayHost.OnGUI)));
        }
        catch
        {
            Unload();
            throw;
        }
        Log.LogInfo($"海洋盛宴模组面板 {PluginVersion.Package} 已加载 · {panel.Shortcut}");
    }

    public override bool Unload()
    {
        OverlayHost.Active = null;
        OverlayHost.Report = null;
        hooks.UnpatchSelf();
        overlay?.Dispose();
        return true;
    }
}
