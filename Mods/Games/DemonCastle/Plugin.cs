using BepInEx;
using BepInEx.Unity.Mono;
using HarmonyLib;
using kairo.unity.ui;
using UnityEngine;
using GameCanvas = kairo.unity.ui.Canvas;

namespace KairoMods;

internal static class GameInfo
{
    public const string Id = "snowcup.kairomods.demoncastle";
    public const string Process = "KairoGames.exe";
    public const string Title = "魔王城物语";
    public const int Height = 920;
}

[BepInPlugin(GameInfo.Id, GameInfo.Title + " · 模组面板", PluginVersion.Loader)]
[BepInProcess(GameInfo.Process)]
public sealed class Plugin : BaseUnityPlugin
{
    private Overlay? overlay;
    private readonly Harmony hooks = new(GameInfo.Id);

    private void Awake()
    {
        var key = MenuShortcut.Read(message => Logger.LogWarning(message));
        Config.SaveOnConfigSet = false;
        var zoom = Config.Bind("Overlay", "Zoom", 100);
        var gameplay = new Gameplay(hooks, message => Logger.LogWarning(message));
        var block = Config.Bind("Steam", "BlockAchievements", false);
        if (block.Value) gameplay.SetSteamBlocked(true);
        gameplay.SaveSteamChoice = enabled =>
        {
            block.Value = enabled;
            try { Config.Save(); return true; }
            catch (Exception ex) { Logger.LogWarning(ex); return false; }
        };
        var panel = new Panel(key, gameplay, message => Logger.LogWarning(message))
        {
            Zoom = Math.Clamp(zoom.Value, 70, 150)
        };
        overlay = new Overlay(panel, message => Logger.LogInfo(message), () =>
        {
            zoom.Value = panel.Zoom;
            try { Config.Save(); }
            catch (Exception ex) { Logger.LogWarning(ex); }
        });
        OverlayHost.Active = overlay;
        OverlayHost.Report = ex => { Gameplay.Detach(); Logger.LogError(ex); };
        try
        {
            hooks.Patch(AccessTools.Method(typeof(IApplication), "Update"),
                prefix: new HarmonyMethod(typeof(OverlayHost), nameof(OverlayHost.Update)));
            hooks.Patch(AccessTools.Method(typeof(IApplication), "OnGUI"),
                prefix: new HarmonyMethod(typeof(OverlayHost), nameof(OverlayHost.BeforeGUI)),
                postfix: new HarmonyMethod(typeof(OverlayHost), nameof(OverlayHost.AfterGUI)));

            // KInput is internal in the Mono edition. Its managed methods are still patchable.
            Type input = AccessTools.TypeByName("kairo.unity.ui.KInput");
            var keyGuard = new HarmonyMethod(typeof(OverlayHost), nameof(OverlayHost.AllowGameKey));
            foreach (string name in new[] { "GetKey", "GetKeyDown", "GetKeyUp" })
            {
                hooks.Patch(AccessTools.Method(input, name, new[] { typeof(KeyCode) }), prefix: keyGuard);
                hooks.Patch(AccessTools.Method(typeof(Input), name, new[] { typeof(KeyCode) }), prefix: keyGuard);
            }
            var guard = new HarmonyMethod(typeof(OverlayHost), nameof(OverlayHost.Guard));
            foreach (string name in new[] { nameof(GameCanvas.OnTouchEvent), nameof(GameCanvas.OnTrackballEvent) })
                hooks.Patch(AccessTools.Method(typeof(GameCanvas), name), prefix: guard);
            var allow = new HarmonyMethod(typeof(OverlayHost), nameof(OverlayHost.AllowGamePointer));
            foreach (string name in new[] { "GetMouseWheel", "IsMouseWheelMove" })
                hooks.Patch(AccessTools.Method(input, name), prefix: allow);
        }
        catch
        {
            OnDestroy();
            throw;
        }
        Logger.LogInfo($"{GameInfo.Title}模组面板 {PluginVersion.Package} 已加载 · {panel.Shortcut}");
    }

    private void OnDestroy()
    {
        Gameplay.Detach();
        OverlayHost.Active = null;
        OverlayHost.Report = null;
        hooks.UnpatchSelf();
        overlay?.Dispose();
        overlay = null;
    }
}
