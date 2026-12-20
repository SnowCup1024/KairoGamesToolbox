using UnityEngine;

namespace KairoMods;

public sealed class OverlayHost : MonoBehaviour
{
    internal static Overlay? Active;
    internal static Action<Exception>? Report;
    public OverlayHost(IntPtr pointer) : base(pointer) { }

    public void Update()
    {
        try { Active?.Tick(); }
        catch (Exception ex) { Disable(ex); }
    }

    public void OnGUI()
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
