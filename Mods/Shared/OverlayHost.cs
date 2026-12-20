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

    public static void OnGUI()
    {
        try { Active?.Draw(); }
        catch (Exception ex) { Disable(ex); }
    }

    private static void Disable(Exception ex)
    {
        Active = null;
        Report?.Invoke(ex);
    }
}
