using BepInEx;
using BepInEx.Unity.IL2CPP;
using GameCanvas = kairo.unity.ui.Canvas;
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
        var theme = Config.Bind("Overlay", "Theme", 2);
        var opacity = Config.Bind("Overlay", "Opacity", 96);
        var zoom = Config.Bind("Overlay", "Zoom", 100);
        var panel = new Panel(Math.Clamp(key, 1, 12))
        {
            Theme = Math.Clamp(theme.Value, 0, 2),
            Opacity = Math.Clamp(opacity.Value, 60, 100),
            Zoom = Math.Clamp(zoom.Value, 70, 150)
        };
        overlay = new Overlay(panel, message => Log.LogInfo(message), () =>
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
                prefix: new HarmonyMethod(typeof(OverlayHost), nameof(OverlayHost.Update)));
            hooks.Patch(AccessTools.Method(typeof(IApplication), nameof(IApplication.OnGUI)),
                prefix: new HarmonyMethod(typeof(OverlayHost), nameof(OverlayHost.BeforeGUI)),
                postfix: new HarmonyMethod(typeof(OverlayHost), nameof(OverlayHost.AfterGUI)));

            // Kairo also polls input outside OnGUI. Keep the game loop running and gate only input.
            var guard = new HarmonyMethod(typeof(OverlayHost), nameof(OverlayHost.Guard));
            foreach (string name in new[] { nameof(GameCanvas.CheckInputGuard), nameof(GameCanvas.CheckJoystickGuard),
                         nameof(GameCanvas.OnTouchEvent), nameof(GameCanvas.OnTrackballEvent) })
                hooks.Patch(AccessTools.Method(typeof(GameCanvas), name), prefix: guard);
            var allow = new HarmonyMethod(typeof(OverlayHost), nameof(OverlayHost.AllowGameInput));
            hooks.Patch(AccessTools.Method(typeof(GameCanvas), nameof(GameCanvas.OnInputUpdate)), prefix: allow);
            foreach (string name in new[] { nameof(KInput.GetKey), nameof(KInput.GetKeyDown), nameof(KInput.GetKeyUp),
                         nameof(KInput.GetMouseWheel), nameof(KInput.IsMouseWheelMove) })
                hooks.Patch(AccessTools.Method(typeof(KInput), name), prefix: allow);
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
