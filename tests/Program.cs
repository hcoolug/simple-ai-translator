using System.Drawing;
using System.IO;
using SimpleAITranslator.Capture;
using SimpleAITranslator.Gemini;

namespace SimpleAITranslator.Tests;

internal static class Check
{
    internal static void True(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
    internal static void Equal<T>(T expected, T actual, string message) =>
        True(EqualityComparer<T>.Default.Equals(expected, actual), $"{message}. Expected {expected}, got {actual}");
}

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        TestGesture();
        TestPlacement();
        TestSettings();
        GeminiTests.RunAsync().GetAwaiter().GetResult();
        Console.WriteLine("PASS Gemini HTTP requests, pagination, thinking and errors");
        return args.Contains("--windows") ? WindowTests.Run(args.Contains("--render")) : 0;
    }

    private static void TestGesture()
    {
        var gesture = new CopyGesture();
        CopyStep Press(int ms, int hwnd = 1, bool ctrl = true, bool extra = false) =>
            gesture.OnKey(CopyGesture.C, true, ctrl, extra, ms, hwnd);
        void Release(int ms) => gesture.OnKey(CopyGesture.C, false, true, false, ms, 1);
        Check.Equal(CopyStep.First, Press(0), "Single copy");
        Check.Equal(CopyStep.None, Press(40), "Key auto-repeat");
        Release(50);
        Check.Equal(CopyStep.Translate, Press(170), "Hold Ctrl and tap twice");
        Release(180);
        Check.Equal(CopyStep.First, Press(200), "Triple C should not translate twice");
        Release(210);
        Check.Equal(CopyStep.First, Press(1000), "Too late");
        Release(1010);
        Check.Equal(CopyStep.First, Press(1200, 2), "Focus change");
        Release(1210);
        gesture.Cancel();
        Check.Equal(CopyStep.First, Press(1300, 2), "Intervening mouse click");
        Release(1310);
        Check.Equal(CopyStep.None, Press(1400, 2, extra: true), "Ctrl+Shift+C");
        Release(1410);
        Check.Equal(CopyStep.None, Press(1500, ctrl: false), "Plain C");
        Release(1510);
        Press(1800);
        Release(1810);
        gesture.OnKey(0xA2, false, false, false, 1850, 1);
        gesture.OnKey(0xA2, true, true, false, 1900, 1);
        Check.Equal(CopyStep.Translate, Press(1950), "Two independent copies");
        Console.WriteLine("PASS Ctrl+C+C");
    }

    private static void TestPlacement()
    {
        var work = new Rectangle(-1920, -200, 1920, 1040);
        foreach (double scale in new[] { 1d, 1.25, 1.5, 2 })
        foreach (var area in new[] { new Rectangle(-1920, -200, 33, 18), new(-800, 800, 800, 40),
            new(-1030, 55, 880, 600), new(-1270, -203, 510, 1900) })
        {
            var popup = OverlayPlacement.Calculate(work, area, area.Location, scale, 32, _ => 135);
            int margin = (int)Math.Ceiling(OverlayPlacement.Shadow * scale);
            popup.Inflate(-margin, -margin);
            Check.True(work.Contains(popup), "Popup inside monitor");
            Check.True(popup.Contains(Rectangle.Intersect(work, area)), "Popup covers selection");
        }
        var cursor = new Point(-85, -190);
        var fallback = OverlayPlacement.Calculate(work, null, cursor, 1.5, 20000, _ => 100000);
        Check.True(fallback.Contains(cursor) && fallback.Height < work.Height, "Scroll long text near pointer");
        Console.WriteLine("PASS selection, monitor boundaries and DPI");
    }

    private static void TestSettings()
    {
        string file = Path.Combine(Path.GetTempPath(), $"simple-ai-translator-test-{Guid.NewGuid()}.json");
        try
        {
            var store = new PreferenceStore(file);
            Check.True(!store.Load().Ready, "New profile");
            var settings = new Preferences { ApiKey = "private-test-credential", ModelId = "gemini-example",
                Effort = Effort.Medium, Language = "영어", CloseSeconds = 15 };
            store.Save(settings);
            Check.True(!File.ReadAllText(file).Contains(settings.ApiKey), "Key must not be stored in clear text");
            Check.Equal(settings, store.Load(), "Settings round trip");
            store.Save(new Preferences());
            Check.True(!store.Load().Ready, "Forget credentials");
            Console.WriteLine("PASS per-user DPAPI settings");
        }
        finally { File.Delete(file); }
    }
}
