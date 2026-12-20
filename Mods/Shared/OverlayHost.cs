namespace KairoMods;

internal static class OverlayHost
{
    internal static Overlay? Active;
    internal static Action<Exception>? Report;

    public static void Update()
    {
        try { Active?.Tick(); }
        catch (Exception ex) { Disable(ex); }
    }

    public static bool AllowGameKey(UnityEngine.KeyCode __0) => Active?.BlocksKey(__0) != true;

    public static bool AllowGamePointer()
    {
        try { return Active?.BlocksPointer() != true; }
        catch (Exception ex) { Disable(ex); return true; }
    }

    public static bool Guard(ref bool __result)
    {
        if (AllowGamePointer()) return true;
        __result = true;
        return false;
    }

    public static bool BeforeGUI()
    {
        return Draw(false);
    }
    public static void AfterGUI() => Draw(true);

    // Consume input before the game sees it, paint after the game's own GUI.
    private static bool Draw(bool repaint)
    {
        if (Active == null) return true;
        try
        {
            var e = UnityEngine.Event.current;
            if (e == null || (e.type == UnityEngine.EventType.Repaint) != repaint) return true;
            bool keyboard = e.isKey;
            Active.Draw();
            return !keyboard || e.type != UnityEngine.EventType.Used;
        }
        catch (Exception ex) { Disable(ex); return true; }
    }

    private static void Disable(Exception ex)
    {
        Active = null;
        Report?.Invoke(ex);
    }
}
