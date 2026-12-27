using System.ComponentModel;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Threading;

namespace SimpleAITranslator.Capture;

internal sealed record SelectionSnapshot(string Text, Rectangle? Bounds, Point Cursor, nint SourceWindow);

internal sealed class SelectionMonitor : IDisposable
{
    private readonly Dispatcher _dispatcher;
    private readonly CopyGesture _gesture = new();
    private readonly Native.Hook _keyboardCallback, _mouseCallback;
    private readonly SemaphoreSlim _automationSlot = new(1);
    private readonly SemaphoreSlim _clipboardSlot = new(1);
    private nint _keyboardHook, _mouseHook;
    private (Point Point, nint Window)? _anchor;
    private (Rectangle Bounds, nint Window, long Time)? _drag;
    private uint _beforeCopy;
    private int _revision;
    private bool _disposed;

    internal event Action<SelectionSnapshot>? Selected;

    internal SelectionMonitor(Dispatcher dispatcher)
    {
        _dispatcher = dispatcher;
        // Keep both delegates rooted for the full lifetime of the native hooks.
        _keyboardCallback = Keyboard;
        _mouseCallback = Mouse;
    }

    internal void Start()
    {
        _dispatcher.VerifyAccess();
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_keyboardHook != 0)
            return;

        nint module = Native.GetModuleHandle(null);
        _keyboardHook = Native.SetWindowsHookEx(13, _keyboardCallback, module, 0); // WH_KEYBOARD_LL
        if (_keyboardHook == 0)
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Ctrl+C+C 단축키를 등록할 수 없습니다.");
        // Optional, only for applications without accessible selection ranges.
        _mouseHook = Native.SetWindowsHookEx(14, _mouseCallback, module, 0); // WH_MOUSE_LL
    }

    private static bool IsDown(int key) => Native.GetAsyncKeyState(key) < 0;

    private nint Keyboard(int code, nint message, nint data)
    {
        if (code == 0 && !_disposed)
        {
            int key = Marshal.ReadInt32(data); // KBDLLHOOKSTRUCT.vkCode
            bool down = message is 0x100 or 0x104; // WM_KEYDOWN, WM_SYSKEYDOWN
            bool control = down && key == CopyGesture.C && IsDown(CopyGesture.Control);
            bool other = control && (IsDown(0x10) || IsDown(0x12) || IsDown(0x5B) || IsDown(0x5C));
            nint window = 0;
            if (control && !other)
            {
                window = Native.GetForegroundWindow();
                Native.GetWindowThreadProcessId(window, out var process);
                if (process == Environment.ProcessId)
                    window = 0; // Never copy from our own settings or translation window.
            }
            else if (down && !CopyGesture.IsControl(key))
                _drag = null;

            long now = Environment.TickCount64;
            switch (_gesture.OnKey(key, down, control, other, now, window))
            {
                case CopyStep.First:
                    _beforeCopy = Native.GetClipboardSequenceNumber();
                    break;
                case CopyStep.Translate:
                    Native.GetCursorPos(out var cursor);
                    Rectangle? bounds = _drag is { } drag && drag.Window == window && now - drag.Time < 15_000
                        ? drag.Bounds : null;
                    _drag = null;
                    uint before = _beforeCopy;
                    int revision = ++_revision;
                    // Return immediately so the original Ctrl+C reaches its destination.
                    _dispatcher.InvokeAsync(() => { _ = CaptureAsync(revision, window, cursor, bounds, before); });
                    break;
            }
        }
        return Native.CallNextHookEx(0, code, message, data);
    }

    private nint Mouse(int code, nint message, nint data)
    {
        // A click or drag between presses can change the selection, even
        // inside one window. Moving the pointer alone is harmless.
        if (code == 0 && !_disposed && message == 0x200 && _anchor.HasValue)
            _gesture.Cancel();
        if (code == 0 && !_disposed && message is 0x201 or 0x202 or 0x204 or 0x207 or 0x20A or 0x20B or 0x20E)
        {
            _gesture.Cancel();
            _drag = null;
            if (message == 0x201) // WM_LBUTTONDOWN
            {
                Point point = Marshal.PtrToStructure<Point>(data);
                _anchor = (point, Native.RootAt(point));
            }
            else
            {
                if (message == 0x202 && _anchor is { } start) // WM_LBUTTONUP
                {
                    Point end = Marshal.PtrToStructure<Point>(data);
                    if ((Math.Abs(end.X - start.Point.X) >= 4 || Math.Abs(end.Y - start.Point.Y) >= 4)
                        && Native.RootAt(end) == start.Window)
                    {
                        var bounds = Rectangle.FromLTRB(Math.Min(start.Point.X, end.X) - 2, Math.Min(start.Point.Y, end.Y) - 10,
                            Math.Max(start.Point.X, end.X) + 2, Math.Max(start.Point.Y, end.Y) + 10);
                        _drag = (bounds, start.Window, Environment.TickCount64);
                    }
                }
                _anchor = null;
            }
        }
        return Native.CallNextHookEx(0, code, message, data);
    }

    private async Task CaptureAsync(int revision, nint window, Point cursor, Rectangle? drag, uint before)
    {
        if (_disposed || revision != _revision)
            return;

        var (text, verify) = await ReadAsync(_clipboardSlot, () => SelectionReader.ReadClipboard(window, before),
            500, (string.Empty, false));
        if (_disposed || revision != _revision)
            return;

        var selection = await ReadAsync(_automationSlot,
            () => SelectionReader.Inspect(window, cursor, verify ? text : null), 320, default(SelectionInfo));
        if (selection.Password || (verify && !selection.Confirmed))
            text = string.Empty;
        if (!_disposed && revision == _revision)
            Selected?.Invoke(new SelectionSnapshot(text, selection.Bounds ?? drag, cursor, window));
    }

    private static async Task<T> ReadAsync<T>(SemaphoreSlim slot, Func<T> read, int timeout, T fallback)
    {
        // One outstanding call per provider at most, even if an application hangs.
        long started = Environment.TickCount64;
        if (!await slot.WaitAsync(timeout))
            return fallback;
        var remaining = timeout - (Environment.TickCount64 - started);
        if (remaining <= 0)
        {
            slot.Release();
            return fallback;
        }
        var work = Task.Run(() =>
        {
            try { return read(); }
            finally { slot.Release(); }
        });
        try { return await work.WaitAsync(TimeSpan.FromMilliseconds(remaining)); }
        catch (TimeoutException) { return fallback; }
    }

    public void Dispose()
    {
        _disposed = true;
        if (_keyboardHook != 0) Native.UnhookWindowsHookEx(_keyboardHook);
        if (_mouseHook != 0) Native.UnhookWindowsHookEx(_mouseHook);
        _keyboardHook = _mouseHook = 0;
    }
}
