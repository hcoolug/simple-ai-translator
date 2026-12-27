using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Automation;
using System.Windows.Automation.Text;

namespace SimpleAITranslator.Capture;

internal readonly record struct SelectionInfo(bool Password, Rectangle? Bounds, bool Confirmed = false);

internal static class SelectionReader
{
    // Run on an MTA worker. Providers are in other processes and can take
    // arbitrarily long to respond. Only check the selected text if the
    // clipboard was written by another process, e.g. a browser helper.
    internal static SelectionInfo Inspect(nint sourceWindow, Point cursor, string? expected)
    {
        try
        {
            if (Native.GetForegroundWindow() != sourceWindow)
                return default;

            var info = InspectElement(AutomationElement.FocusedElement, expected);
            if (info.Password || info.Confirmed || info.Bounds.HasValue || Native.RootAt(cursor) != sourceWindow)
                return info;

            // A browser may expose the document under the pointer while a
            // different element (e.g. the tab) retains keyboard focus.
            return InspectElement(AutomationElement.FromPoint(new System.Windows.Point(cursor.X, cursor.Y)), expected);
        }
        catch (Exception)
        {
            // The element may disappear during traversal or reject a pattern.
            return default;
        }
    }

    private static SelectionInfo InspectElement(AutomationElement? element, string? expected)
    {
        for (int depth = 0; depth < 8 && element != null && element != AutomationElement.RootElement; depth++)
        {
            if (element.Current.IsPassword)
                return new SelectionInfo(true, null);

            if (element.TryGetCurrentPattern(TextPattern.Pattern, out var pattern) &&
                pattern is TextPattern text && text.SupportedTextSelection != SupportedTextSelection.None)
            {
                Rectangle? bounds = null;
                bool confirmed = false;
                var ranges = text.GetSelection();
                foreach (var range in ranges)
                {
                    // Some providers also return a rectangle for the caret.
                    if (range.CompareEndpoints(TextPatternRangeEndpoint.Start, range, TextPatternRangeEndpoint.End) == 0)
                        continue;

                    if (expected != null && ranges.Length == 1)
                        confirmed = range.GetText(-1).ReplaceLineEndings().Trim() == expected.ReplaceLineEndings().Trim();

                    foreach (var box in range.GetBoundingRectangles())
                    {
                        if (box.IsEmpty || box.Width <= 0 || box.Height <= 0)
                            continue;
                        var line = Rectangle.FromLTRB((int)Math.Floor(box.Left), (int)Math.Floor(box.Top),
                            (int)Math.Ceiling(box.Right), (int)Math.Ceiling(box.Bottom));
                        bounds = bounds.HasValue ? Rectangle.Union(bounds.Value, line) : line;
                    }
                }
                if (bounds.HasValue || confirmed)
                    return new SelectionInfo(false, bounds, confirmed);
            }

            element = TreeWalker.RawViewWalker.GetParent(element);
        }
        return default;
    }

    internal static (string Text, bool Verify) ReadClipboard(nint sourceWindow, uint beforeCopy)
    {
        // Allow the second native copy to complete. Never reuse the contents
        // from before the gesture, even if the target app ignores Ctrl+C.
        Native.GetWindowThreadProcessId(sourceWindow, out var sourcePid);
        for (int i = 0; i < 12; i++)
        {
            Thread.Sleep(30);
            if (sourcePid == 0 || Native.GetForegroundWindow() != sourceWindow)
                return (string.Empty, false);
            if (Native.GetClipboardSequenceNumber() == beforeCopy || !Native.OpenClipboard(0))
                continue;

            try
            {
                nint owner = Native.GetClipboardOwner();
                Native.GetWindowThreadProcessId(owner, out var ownerPid);

                // CF_UNICODETEXT only. No OLE deserialization, writes, or
                // attempts to restore an older clipboard over a newer copy.
                nint data = Native.GetClipboardData(13);
                if (data == 0)
                    continue;
                nint address = Native.GlobalLock(data);
                if (address == 0)
                    continue;
                try
                {
                    nuint length = Native.GlobalSize(data) / 2;
                    if (length == 0 || length > int.MaxValue)
                        return (string.Empty, false);
                    string text = Marshal.PtrToStringUni(address, (int)length) ?? string.Empty;
                    int end = text.IndexOf('\0');
                    return (end >= 0 ? text[..end] : text, ownerPid != sourcePid);
                }
                finally { Native.GlobalUnlock(data); }
            }
            finally { Native.CloseClipboard(); }
        }
        return (string.Empty, false);
    }
}
