using BepInEx;
using BepInEx.Unity.IL2CPP;
using GameCanvas = kairo.unity.ui.Canvas;
using HarmonyLib;
using kairo.unity.ui;

namespace KairoMods;

[BepInPlugin("snowcup.kairomods.grandgourmet", "ONE PIECE 海洋盛宴 · 模组面板", PluginVersion.Loader)]
[BepInProcess("OPGG.exe")]
public sealed class Plugin : BasePlugin
{
    private Overlay? overlay;
    private readonly Harmony hooks = new("snowcup.kairomods.grandgourmet");

    public override void Load()
    {
        var key = MenuShortcut.Read(message => Log.LogWarning(message));
        Config.SaveOnConfigSet = false;
        var zoom = Config.Bind("Overlay", "Zoom", 100);
        var gameplay = new Gameplay(hooks, message => Log.LogWarning(message));
        var block = Config.Bind("Steam", "BlockAchievements", false);
        // Restore before the first game update, without enabling cheats or waiting for a save.
        if (block.Value) gameplay.SetSteamBlocked(true);
        gameplay.SaveSteamChoice = enabled =>
        {
            block.Value = enabled;
            try { Config.Save(); return true; }
            catch (Exception ex) { Log.LogWarning(ex); return false; }
        };
        var panel = new Panel(key, gameplay, message => Log.LogWarning(message))
        {
            Zoom = Math.Clamp(zoom.Value, 70, 150)
        };
        overlay = new Overlay(panel, message => Log.LogInfo(message), () =>
        {
            zoom.Value = panel.Zoom;
            try { Config.Save(); }
            catch (Exception ex) { Log.LogWarning(ex); }
        });
        OverlayHost.Active = overlay;
        OverlayHost.Report = ex => { Gameplay.Detach(); Log.LogError(ex); };
        // Reuse the game's existing callbacks. No new native IL2CPP class or delegate is registered.
        try
        {
            hooks.Patch(AccessTools.Method(typeof(IApplication), nameof(IApplication.Update)),
                prefix: new HarmonyMethod(typeof(OverlayHost), nameof(OverlayHost.Update)));
            hooks.Patch(AccessTools.Method(typeof(IApplication), nameof(IApplication.OnGUI)),
                prefix: new HarmonyMethod(typeof(OverlayHost), nameof(OverlayHost.BeforeGUI)),
                postfix: new HarmonyMethod(typeof(OverlayHost), nameof(OverlayHost.AfterGUI)));

            // Some canvas shortcuts bypass KInput and query Unity directly.
            var keyGuard = new HarmonyMethod(typeof(OverlayHost), nameof(OverlayHost.AllowGameKey));
            foreach (string name in new[] { nameof(KInput.GetKey), nameof(KInput.GetKeyDown), nameof(KInput.GetKeyUp) })
            {
                hooks.Patch(AccessTools.Method(typeof(KInput), name), prefix: keyGuard);
                hooks.Patch(AccessTools.Method(typeof(UnityEngine.Input), name, new[] { typeof(UnityEngine.KeyCode) }),
                    prefix: keyGuard);
            }

            var guard = new HarmonyMethod(typeof(OverlayHost), nameof(OverlayHost.Guard));
            foreach (string name in new[] { nameof(GameCanvas.OnTouchEvent), nameof(GameCanvas.OnTrackballEvent) })
                hooks.Patch(AccessTools.Method(typeof(GameCanvas), name), prefix: guard);
            var allow = new HarmonyMethod(typeof(OverlayHost), nameof(OverlayHost.AllowGamePointer));
            foreach (string name in new[] { nameof(KInput.GetMouseWheel), nameof(KInput.IsMouseWheelMove) })
                hooks.Patch(AccessTools.Method(typeof(KInput), name), prefix: allow);
        }
        catch
        {
            Unload();
            throw;
        }
        Log.LogInfo($"ONE PIECE 海洋盛宴模组面板 {PluginVersion.Package} 已加载 · {panel.Shortcut}");
    }

    public override bool Unload()
    {
        Gameplay.Detach();
        OverlayHost.Active = null;
        OverlayHost.Report = null;
        hooks.UnpatchSelf();
        overlay?.Dispose();
        return true;
    }
}
