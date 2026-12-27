using System.IO;
using System.Net;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using SimpleAITranslator.Capture;
using SimpleAITranslator.Gemini;
using Rectangle = System.Drawing.Rectangle;

namespace SimpleAITranslator.Tests;

internal static class WindowTests
{
    public static int Run(bool render)
    {
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/SimpleAITranslator;component/Theme.xaml", UriKind.Relative) });
        app.Startup += async (_, _) =>
        {
            try
            {
                await TestWindowsAsync(render);
                app.Shutdown();
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex);
                app.Shutdown(1);
            }
        };
        return app.Run();
    }

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(nint hwnd, out RECT bounds);

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left, Top, Right, Bottom;
    }

    private static void CheckCoverage(nint hwnd, Rectangle area)
    {
        Check.True(GetWindowRect(hwnd, out var rect), "Read popup bounds");
        var popup = Rectangle.FromLTRB(rect.Left, rect.Top, rect.Right, rect.Bottom);
        Check.True(popup.Contains(area), $"Selection {area} under popup {popup}");
    }

    private static async Task TestWindowsAsync(bool render)
    {
        var handler = new FakeGemini();
        using var http = new HttpClient(handler);
        var client = new GeminiClient(http);
        Preferences prefs = new();
        var settings = new SettingsWindow(client, prefs, p => prefs = p);
        settings.Show();
        await Idle();
        if (render) Snapshot(settings, "first");
        Check.True(!settings.SaveButton.IsEnabled, "Require configuration");
        settings.KeyInput.Password = "local-test-key";
        settings.RefreshButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Idle();
        Check.Equal(1, settings.ModelInput.Items.Count, "Load models");
        settings.ModelInput.SelectedIndex = 0;
        Check.Equal(6, settings.EffortInput.Items.Count, "All Helium levels appear in settings");
        settings.EffortInput.SelectedValue = Effort.Low;
        settings.RefreshButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Idle();
        Check.True(settings.EffortInput.IsEnabled && settings.EffortInput.SelectedValue is Effort.Low, "Keep effort after refresh");
        if (render) Snapshot(settings, "configured");
        Check.True(settings.SaveButton.IsEnabled, "Enable save");
        settings.SaveButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check.True(prefs.Ready && prefs.Effort == Effort.Low && prefs.CloseSeconds == 0, "Save controls");
        var reopened = new SettingsWindow(client, prefs, p => prefs = p);
        reopened.Show();
        await Idle();
        Check.True(reopened.EffortInput.SelectedValue is Effort.Low, "Restore the manual level on reopen");
        reopened.Close();

        var area = new Rectangle(110, 150, 430, 90);
        var first = new SelectionSnapshot("example", area, area.Location, 1);
        bool openedSettings = false;
        var popup = new TranslationWindow(client, () => openedSettings = true);
        await popup.PresentAsync(first, new());
        await Idle();
        nint hwnd = new WindowInteropHelper(popup).Handle;
        CheckCoverage(hwnd, area);
        popup.OpenSettings.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check.True(popup.IsVisible && openedSettings, "Keep popup open while viewing settings");
        if (render) Snapshot(popup, "setup");

        handler.Status = HttpStatusCode.Unauthorized;
        await popup.PresentAsync(first, prefs);
        Check.True(popup.NoticeTitle.Text.Contains("API 키") && !popup.Result.IsVisible, "Invalid key notice");
        handler.Status = HttpStatusCode.NotFound;
        await popup.PresentAsync(first, prefs);
        Check.True(popup.NoticeTitle.Text.Contains("모델") && !popup.Result.IsVisible, "Missing model notice");
        await Idle();
        if (render) Snapshot(popup, "unavailable");

        handler.Status = HttpStatusCode.OK;
        var delayed = popup.PresentAsync(first, prefs);
        await handler.Started.Task.WaitAsync(TimeSpan.FromSeconds(4));
        var other = new Rectangle(600, 360, 75, 24);
        var second = first with { Text = "next", Bounds = other };
        await popup.PresentAsync(second, prefs);
        handler.Release.SetResult();
        await delayed;
        await Idle();
        Check.Equal(hwnd, new WindowInteropHelper(popup).Handle, "Reuse window");
        CheckCoverage(hwnd, other);
        Check.True(popup.Result.IsVisible && popup.Result.Text.StartsWith("다른 문장"), "Latest result wins");
        Check.Equal("LOW", handler.SentLevel, "Popup sends the manual level saved by the settings window");
        if (render) Snapshot(popup, "translation");

        handler.Long = true;
        await popup.PresentAsync(first, prefs);
        await Idle();
        Check.True(popup.Result.ExtentHeight > popup.Result.ViewportHeight, "Long translation scrolls");
        if (render) Snapshot(popup, "long");
        popup.Dismiss();
        Check.True(!popup.IsVisible && popup.Result.Text == "", "Hide and clear on close");
        await popup.PresentAsync(first, prefs);
        Check.Equal(hwnd, new WindowInteropHelper(popup).Handle, "Reuse after close");
        popup.Dismiss();
        Console.WriteLine("PASS settings, error notices, single-window reuse, positioning, cancellation and scrolling");
    }

    private static async Task Idle() => await Dispatcher.CurrentDispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);

    private static void Snapshot(Window window, string name)
    {
        var element = (FrameworkElement)window;
        var bitmap = new RenderTargetBitmap((int)element.ActualWidth, (int)element.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(element);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        Directory.CreateDirectory(".buildhome");
        using var stream = File.Create(Path.Combine(".buildhome", name + ".png"));
        encoder.Save(stream);
    }

    private sealed class FakeGemini : HttpMessageHandler
    {
        public HttpStatusCode Status = HttpStatusCode.OK;
        public bool Long;
        public string? SentLevel;
        public readonly TaskCompletionSource Started = new();
        public readonly TaskCompletionSource Release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private const string Metadata = """
            {"name":"models/gemini-4-helium","thinking":true,"supportedGenerationMethods":["generateContent"]}
            """;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            string json = request.RequestUri!.AbsolutePath.EndsWith("/models") ? @"{""models"":[" + Metadata + "]}" : Metadata;
            if (request.Method == HttpMethod.Post)
            {
                using var body = System.Text.Json.JsonDocument.Parse(await request.Content!.ReadAsStringAsync(token));
                SentLevel = body.RootElement.GetProperty("generationConfig").GetProperty("thinkingConfig")
                    .GetProperty("thinkingLevel").GetString();
                string answer = "다른 문장을 선택하고 다시 복사하면 이 창에서 새 번역을 볼 수 있어요.";
                if (!Started.Task.IsCompleted)
                {
                    Started.SetResult();
                    await Release.Task.ConfigureAwait(false);
                    answer = "Discard stale response";
                }
                if (Long) answer = string.Join(" ", Enumerable.Repeat(answer, 100));
                json = """{"candidates":[{"content":{"parts":[{"text":""" + System.Text.Json.JsonSerializer.Serialize(answer) + "} ]}}]}";
            }
            return new HttpResponseMessage(Status) { Content = new StringContent(json) };
        }
    }
}
