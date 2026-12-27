namespace SimpleAITranslator.Capture;

internal enum CopyStep { None, First, Translate }

internal sealed class CopyGesture
{
    internal const int C = 0x43;
    internal const int Control = 0x11;
    internal const int IntervalMs = 550;

    private bool _cDown;
    private long _firstTime;
    private nint _firstWindow;

    internal static bool IsControl(int key) => key is Control or 0xA2 or 0xA3;

    internal void Cancel() => _firstWindow = 0;

    internal CopyStep OnKey(int virtualKey, bool down, bool control, bool otherModifier,
                            long milliseconds, nint sourceWindow)
    {
        if (virtualKey != C)
        {
            if (down && !IsControl(virtualKey))
                Cancel();
            return CopyStep.None;
        }

        if (!down)
        {
            _cDown = false;
            return CopyStep.None;
        }
        if (_cDown)
            return CopyStep.None; // Auto-repeat is still the same press.
        _cDown = true;

        if (!control || otherModifier || sourceWindow == 0)
        {
            _firstWindow = 0;
            return CopyStep.None;
        }

        if (_firstWindow == sourceWindow && milliseconds - _firstTime is >= 0 and <= IntervalMs)
        {
            _firstWindow = 0;
            return CopyStep.Translate;
        }

        _firstWindow = sourceWindow;
        _firstTime = milliseconds;
        return CopyStep.First;
    }
}
