using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace SimpleAITranslator;

internal static class OverlayPlacement
{
    // UI Automation and the mouse report physical pixels. Only the WPF
    // content measurements use device independent units.
    internal const int Shadow = 10;
    private const int Header = 44;

    internal static Rectangle Calculate(Rectangle work, Rectangle? selection, Point cursor,
        double scale, int characters, Func<double, double> measureHeight)
    {
        int Px(double dips) => (int)Math.Ceiling(dips * scale);
        int shadow = Px(Shadow);
        var anchor = selection is { Width: > 0, Height: > 0 } box && work.IntersectsWith(box)
            ? Rectangle.Intersect(work, box)
            : new Rectangle(cursor.X, cursor.Y, 0, 0);

        int desired = Px(Math.Clamp(320 + Math.Sqrt(characters) * 11, 344, 640));
        int width = Math.Min(work.Width, Math.Max(desired, anchor.Width + Px(26)));
        int natural = Px(measureHeight(width / scale));
        int height = Math.Max(anchor.Height + Px(Header + 22),
            Math.Min(natural, (int)(work.Height * 0.72)));
        height = Math.Min(work.Height, height);

        // Keep the selection under the opaque card, with its centre under the
        // translation body. Give up exterior shadow first at monitor edges.
        int x = Math.Clamp(anchor.Left + (anchor.Width - width) / 2, work.Left, work.Right - width);
        int y = Math.Clamp(anchor.Top + (anchor.Height - height - Px(Header)) / 2, work.Top, work.Bottom - height);
        return Rectangle.FromLTRB(x - shadow, y - shadow, x + width + shadow, y + height + shadow);
    }

    internal static void Position(nint hwnd, Rectangle? bounds, Point cursor, int characters,
        Func<double, double> measureHeight)
    {
        var screen = bounds is { } rect ? Screen.FromRectangle(rect) : Screen.FromPoint(cursor);
        if (bounds.HasValue && !screen.Bounds.IntersectsWith(bounds.Value))
            screen = Screen.FromPoint(cursor);

        // Crossing a monitor boundary can cause WPF to resize the HWND for
        // WM_DPICHANGED during SetWindowPos. Measure again at the new scale.
        for (int pass = 0; pass < 2; pass++)
        {
            uint dpi = GetDpiForWindow(hwnd);
            var target = Calculate(screen.WorkingArea, bounds, cursor, dpi == 0 ? 1 : dpi / 96d,
                characters, measureHeight);
            const uint noActivate = 0x10;
            SetWindowPos(hwnd, new nint(-1), target.X, target.Y, target.Width, target.Height, noActivate);
            if (dpi == GetDpiForWindow(hwnd))
                break;
        }
    }

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(nint hwnd);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(nint hwnd, nint after, int x, int y, int width, int height, uint flags);
}
