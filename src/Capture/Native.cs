using System.Drawing;
using System.Runtime.InteropServices;

namespace SimpleAITranslator.Capture;

internal static class Native
{
    internal delegate nint Hook(int code, nint message, nint data);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    internal static extern nint GetModuleHandle(string? name);

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    internal static extern nint SetWindowsHookEx(int id, Hook callback, nint module, uint threadId);

    [DllImport("user32.dll")]
    internal static extern bool UnhookWindowsHookEx(nint hook);

    [DllImport("user32.dll")]
    internal static extern nint CallNextHookEx(nint hook, int code, nint message, nint data);

    [DllImport("user32.dll")]
    internal static extern short GetAsyncKeyState(int key);

    [DllImport("user32.dll")]
    internal static extern nint GetForegroundWindow();

    [DllImport("user32.dll")]
    internal static extern uint GetWindowThreadProcessId(nint window, out uint processId);

    [DllImport("user32.dll")]
    internal static extern bool GetCursorPos(out Point cursor);

    [DllImport("user32.dll")]
    private static extern nint WindowFromPoint(Point point);

    [DllImport("user32.dll")]
    private static extern nint GetAncestor(nint window, uint flags);

    internal static nint RootAt(Point position) => GetAncestor(WindowFromPoint(position), 2); // GA_ROOT

    [DllImport("user32.dll")]
    internal static extern uint GetClipboardSequenceNumber();

    [DllImport("user32.dll")]
    internal static extern bool OpenClipboard(nint owner);

    [DllImport("user32.dll")]
    internal static extern bool CloseClipboard();

    [DllImport("user32.dll")]
    internal static extern nint GetClipboardOwner();

    [DllImport("user32.dll")]
    internal static extern nint GetClipboardData(uint format);

    [DllImport("kernel32.dll")]
    internal static extern nint GlobalLock(nint handle);

    [DllImport("kernel32.dll")]
    internal static extern bool GlobalUnlock(nint handle);

    [DllImport("kernel32.dll")]
    internal static extern nuint GlobalSize(nint handle);
}
