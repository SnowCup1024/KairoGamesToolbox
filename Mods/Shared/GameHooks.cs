using Marshal = System.Runtime.InteropServices.Marshal;
using HarmonyLib;
using Il2CppInterop.Runtime;
using kairo.unity.ui;
using main;
using Steamworks;
using Trophy = kairo.unity.util.Trophy;
using GameForm = form.GameForm;
namespace KairoMods;

internal sealed partial class Gameplay
{
    // Keep the guard independent of the overlay lifetime, including rendering errors.
    private static Gameplay? guarded;
    private readonly HashSet<string> installedGuards = new();

    protected override bool EnsureSteamGuard()
    {
        guarded = this;
        try { return InstallSteamGuard(); }
        catch (Exception ex)
        {
            warn($"Steam 成就接口不可用：{ex}");
            return false;
        }
    }

    private bool InstallSteamGuard()
    {
        bool complete = true;
        Protect(typeof(SteamUserStats), nameof(SteamUserStats.SetAchievement));
        Protect(typeof(SteamUserStats), nameof(SteamUserStats.IndicateAchievementProgress));
        Protect(typeof(SteamUserStats), nameof(SteamUserStats.StoreStats));
        Protect(typeof(Trophy), nameof(Trophy.Unlock));
        return complete;

        void Protect(Type type, string name)
        {
            if (installedGuards.Contains(name)) return;
            try
            {
                hooks.Patch(AccessTools.Method(type, name),
                    prefix: new HarmonyMethod(typeof(Gameplay), nameof(CanSend)));
                installedGuards.Add(name);
            }
            catch (Exception ex)
            {
                complete = false;
                warn($"Steam 成就拦截失败 {type.Name}.{name}：{ex}");
            }
        }
    }

    // Skipping the original returns false for Steam's boolean APIs.
    private static bool CanSend() => guarded?.BlockSteam != true;

    // Resolving AppData through Harmony triggers its native class initializer.
    // Check an already running form through KairoLibrary before touching game types.
    private static string? BaseScreen()
    {
        var manager = IApplication.GetCurrentApp()?.GetFormManager();
        if (manager == null) return null;
        for (int i = manager.GetFormsNum()-1; i >= 0; i--)
        {
            var screen = manager.GetForm(i);
            if (screen == null) continue;
            var klass = IL2CPP.il2cpp_object_get_class(screen.Pointer);
            if (klass == IntPtr.Zero) continue;
            var name = Marshal.PtrToStringUTF8(IL2CPP.il2cpp_class_get_name(klass));
            if (name is nameof(GameForm) or "TitleForm") return name;
        }
        return null;
    }

    // Main.OnUpdate takes the Unity frame budget from the current form.
    // Scale that budget without replaying input or re-entering a form's update.
    private static void FrameRate(ref int __result)
    {
        // Preserve the low-rate idle mode. Apply the multiplier to the native rate only.
        if (__result is > 2 and <= 120 && active is { Ready: true, Cheats: true } g && g.gear.Enabled)
            __result *= g.gear.Value;
    }

}
