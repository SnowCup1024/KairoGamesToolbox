using System.Runtime.InteropServices;
using KairosoftGameToolbox.Core;

namespace KairosoftGameToolbox.Services;

internal sealed class TrayIcon : IDisposable
{
    private const uint Callback = 0x8000 + 81;
    private readonly uint taskbarCreated = RegisterWindowMessageW("TaskbarCreated");
    private readonly SubclassProc handler;
    private readonly Action restore, exit;
    private IconData data;
    private bool installed;
    public event Action? Minimized;

    public TrayIcon(nint window, nint icon, Action restore, Action exit)
    {
        this.restore = restore;
        this.exit = exit;
        handler = Handle;
        data = new IconData
        {
            Size = (uint)Marshal.SizeOf<IconData>(), Window = window, Id = 1, Flags = 7,
            Message = Callback, Icon = icon, Tip = ShellText.Title
        };
        if (!SetWindowSubclass(window, handler, 81, 0)) data.Window = 0;
    }

    public bool Show()
    {
        if (installed) return true;
        return installed = data.Window != 0 && data.Icon != 0 && Shell_NotifyIconW(0, ref data);
    }

    public void Hide()
    {
        if (installed) Shell_NotifyIconW(2, ref data);
        installed = false;
    }

    private nint Handle(nint hwnd, uint msg, nuint w, nint l, nuint id, nuint reference)
    {
        try
        {
            if (msg == 5 && w == 1) Minimized?.Invoke(); // WM_SIZE, SIZE_MINIMIZED
            if (msg == Callback && installed)
            {
                if (l == 0x202) restore(); // WM_LBUTTONUP
                if (l == 0x205) ShowMenu(hwnd);
                return 0;
            }
            if (msg == taskbarCreated && msg != 0 && installed)
            {
                installed = false;
                if (!Show()) restore();
            }
        }
        catch (Exception e) { BetaLog.Write("托盘操作失败", e); }
        return DefSubclassProc(hwnd, msg, w, l);
    }

    private void ShowMenu(nint hwnd)
    {
        var menu = CreatePopupMenu();
        if (menu == 0) return;
        try
        {
            AppendMenuW(menu, 0, 1, "打开工具箱");
            AppendMenuW(menu, 0, 2, "退出");
            GetCursorPos(out var pos);
            SetForegroundWindow(hwnd);
            var command = TrackPopupMenu(menu, 0x102, pos.X, pos.Y, 0, hwnd, 0);
            PostMessageW(hwnd, 0, 0, 0);
            if (command == 1) restore();
            if (command == 2) exit();
        }
        finally { DestroyMenu(menu); }
    }

    public void Dispose()
    {
        Hide();
        if (data.Window != 0) RemoveWindowSubclass(data.Window, handler, 81);
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct IconData
    {
        public uint Size;
        public nint Window;
        public uint Id, Flags, Message;
        public nint Icon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Tip;
        public uint State, Mask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string? Info;
        public uint Timeout;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string? Title;
        public uint InfoFlags;
        public Guid Guid;
        public nint Balloon;
    }

    private delegate nint SubclassProc(nint hwnd, uint msg, nuint w, nint l, nuint id, nuint reference);
    [DllImport("comctl32.dll")] private static extern bool SetWindowSubclass(nint hwnd, SubclassProc proc, nuint id, nuint reference);
    [DllImport("comctl32.dll")] private static extern bool RemoveWindowSubclass(nint hwnd, SubclassProc proc, nuint id);
    [DllImport("comctl32.dll")] private static extern nint DefSubclassProc(nint hwnd, uint msg, nuint w, nint l);
    [DllImport("shell32.dll", ExactSpelling = true)] private static extern bool Shell_NotifyIconW(uint command, ref IconData data);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)] private static extern uint RegisterWindowMessageW(string name);
    [DllImport("user32.dll")] private static extern nint CreatePopupMenu();
    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)] private static extern bool AppendMenuW(nint menu, uint flags, nuint id, string text);
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out System.Drawing.Point point);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(nint hwnd);
    [DllImport("user32.dll")] private static extern uint TrackPopupMenu(nint menu, uint flags, int x, int y, int reserved, nint hwnd, nint rect);
    [DllImport("user32.dll")] private static extern bool PostMessageW(nint hwnd, uint msg, nuint w, nint l);
    [DllImport("user32.dll")] private static extern bool DestroyMenu(nint menu);
}
