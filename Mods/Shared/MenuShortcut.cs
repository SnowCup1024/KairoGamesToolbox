using System.Runtime.InteropServices;
using UnityEngine;

namespace KairoMods;

// Unity may report a short key press only via OnGUI. The same press can also
// reach multiple Update and GUI callbacks. Rearm only after the function key is up.
internal sealed class MenuShortcut
{
    private readonly KeyCode key;
    private readonly int virtualKey;
    private readonly Action<string> log;
    private bool latched, observed;
    private long lastDown;
    private const int Control = 0x11, LeftAlt = 0xA4, RightAlt = 0xA5;

    public MenuShortcut(int number, Action<string> log)
    {
        key = KeyCode.F1 + (number - 1);
        virtualKey = 0x70 + number - 1;
        this.log = log;
    }

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int key);

    private static bool Down(int key) => GetAsyncKeyState(key) < 0;

    public bool Pressed(Event? input = null)
    {
        if (!Application.isFocused) return false;
        bool eventDown = input != null && input.type == EventType.KeyDown && input.keyCode == key;
        bool held = eventDown || Down(virtualKey) || Input.GetKey(key) || Input.GetKeyDown(key);
        long now = Environment.TickCount64;
        if (!held)
        {
            if (now - lastDown >= 55) latched = observed = false;
            return false;
        }

        lastDown = now;
        if (latched) return false;
        bool ctrl = Down(Control) || Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl)
            || (eventDown && input!.control);
        bool alt = Down(LeftAlt) || Input.GetKey(KeyCode.LeftAlt) ||
            (eventDown && input!.alt && !Down(RightAlt) && !Input.GetKey(KeyCode.RightAlt));
        if (!observed)
        {
            log($"菜单快捷键 {key} · Ctrl={ctrl} · LeftAlt={alt}");
            observed = true;
        }
        if (!ctrl || !alt) return false;
        latched = true;
        return true;
    }
}
