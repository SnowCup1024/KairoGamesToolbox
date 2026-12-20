using System.Runtime.InteropServices;
using UnityEngine;
using BepInEx;
using KairosoftGameToolbox.Core.Settings;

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
    private const int Control = 0x11, Alt = 0x12, Shift = 0x10;
    private readonly ModShortcut binding;

    internal static ModShortcut Read(Action<string> log)
    {
        try
        {
            var path = Path.Combine(Paths.ConfigPath, ModShortcut.FileName);
            return ModShortcut.Parse(File.ReadAllText(path));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException
                                   or ArgumentException or System.Security.SecurityException or NotSupportedException)
        {
            var fallback = new ModShortcut(true, true, false, 10);
            log($"读取模组快捷键失败，已使用 {fallback}：{ex.Message}");
            return fallback;
        }
    }

    public MenuShortcut(ModShortcut binding, Action<string> log)
    {
        this.binding = binding;
        key = KeyCode.F1 + (binding.Function - 1);
        virtualKey = 0x70 + binding.Function - 1;
        this.log = log;
    }

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int key);

    private static bool Down(int key) => GetAsyncKeyState(key) < 0;

    public KeyCode Key => key;
    public bool Matches(KeyCode code) => code == key && (latched ||
        (Down(Control) == binding.Ctrl && Down(Alt) == binding.Alt && Down(Shift) == binding.Shift));

    public static bool SelectAll(KeyCode code) => code == KeyCode.A && Down(Control);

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
        bool alt = Down(Alt) || Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt)
            || (eventDown && input!.alt);
        bool shift = Down(Shift) || Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift)
            || (eventDown && input!.shift);
        if (!observed)
        {
            log($"菜单快捷键 {key} · Ctrl={ctrl} · Alt={alt} · Shift={shift}");
            observed = true;
        }
        if (ctrl != binding.Ctrl || alt != binding.Alt || shift != binding.Shift) return false;
        latched = true;
        return true;
    }
}
