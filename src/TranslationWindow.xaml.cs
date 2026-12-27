using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using SimpleAITranslator.Capture;
using SimpleAITranslator.Gemini;

namespace SimpleAITranslator;

public partial class TranslationWindow : Window
{
    private readonly GeminiClient _client;
    private readonly Action _settings;
    private readonly DispatcherTimer _timer = new();
    private CancellationTokenSource? _pending;
    private int _seconds;
    private int _revision;

    internal TranslationWindow(GeminiClient client, Action settings)
    {
        _client = client;
        _settings = settings;
        InitializeComponent();
        _timer.Tick += (_, _) => Dismiss();
        MouseEnter += (_, _) => _timer.Stop();
        MouseLeave += (_, _) => RestartTimer();
    }

    internal async Task PresentAsync(SelectionSnapshot selection, Preferences preferences)
    {
        Reset();
        using var request = new CancellationTokenSource();
        _pending = request;
        Target.Text = preferences.Language;
        Model.Text = preferences.Ready
            ? $"{preferences.ModelId} · {EffortOptions.Label(preferences.Effort)}"
            : "Simple AI Translator";
        Model.ToolTip = Model.Text;
        var length = selection.Text.Length;
        try
        {
            if (string.IsNullOrWhiteSpace(selection.Text))
            {
                ShowNotice("복사된 텍스트가 없습니다", "번역할 글을 선택한 다음 Ctrl을 누른 채 C를 빠르게 두 번 눌러 주세요.", false);
                return;
            }
            if (!preferences.Ready)
            {
                ShowNotice("Gemini 연결이 필요합니다", "설정에서 API 키를 입력하고 번역에 사용할 모델을 선택해 주세요.");
                return;
            }

            BusyLabel.Text = "번역 중…";
            Busy.Visibility = Visibility.Visible;
            Fit(selection, length);
            var retries = new Progress<int>(attempt =>
            {
                if (_pending == request)
                    BusyLabel.Text = $"Gemini 혼잡으로 다시 시도 중… ({attempt}/2)";
            });
            var output = await _client.TranslateAsync(preferences.ApiKey, preferences.ModelId, preferences.Effort,
                preferences.Language, selection.Text, request.Token, retries);
            if (request.IsCancellationRequested) return;
            length = Math.Max(length, output.Length);
            Result.Text = output;
            Result.Visibility = CopyButton.Visibility = Visibility.Visible;
            Result.ScrollToHome();
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested) { }
        catch (GeminiException ex)
        {
            if (!request.IsCancellationRequested)
                ShowNotice(ex.Title, ex.Message);
        }
        catch (Exception)
        {
            if (!request.IsCancellationRequested)
                ShowNotice("번역을 마치지 못했습니다", "인터넷 연결과 설정을 확인한 후 다시 시도해 주세요.");
        }
        finally
        {
            if (_pending == request)
            {
                _pending = null;
                Busy.Visibility = Visibility.Collapsed;
                Fit(selection, length);
                _seconds = preferences.CloseSeconds;
                RestartTimer();
            }
        }
    }

    private void Fit(SelectionSnapshot selection, int characters)
    {
        nint handle = new WindowInteropHelper(this).EnsureHandle();
        OverlayPlacement.Position(handle, selection.Bounds, selection.Cursor, characters, width =>
        {
            Card.Measure(new Size(width + 2 * OverlayPlacement.Shadow, double.PositiveInfinity));
            return Card.DesiredSize.Height - 2 * OverlayPlacement.Shadow + 2;
        });
        if (!IsVisible)
            Show();
    }

    private void ShowNotice(string title, string description, bool settingsLink = true)
    {
        NoticeTitle.Text = title;
        NoticeText.Text = description;
        OpenSettings.Visibility = settingsLink ? Visibility.Visible : Visibility.Collapsed;
        Notice.Visibility = Visibility.Visible;
    }

    private void RestartTimer()
    {
        _timer.Stop();
        if (_seconds <= 0 || !IsVisible || IsMouseOver) return;
        _timer.Interval = TimeSpan.FromSeconds(_seconds);
        _timer.Start();
    }

    private void Reset()
    {
        _revision++;
        _pending?.Cancel();
        _pending = null;
        _timer.Stop();
        _seconds = 0;
        Result.Clear();
        Busy.Visibility = Notice.Visibility = Result.Visibility = CopyButton.Visibility = Visibility.Collapsed;
        CopyButton.Content = "\uE8C8";
        CopyButton.ToolTip = "번역문 복사";
    }

    internal void Dismiss()
    {
        Reset();
        Hide();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        // Reuse the HWND even after Alt+F4. Explicit app shutdown still closes it.
        e.Cancel = true;
        Dismiss();
        base.OnClosing(e);
    }

    private void DragHeader(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed)
            DragMove();
    }

    private void CloseClick(object sender, RoutedEventArgs e) => Dismiss();

    private void SettingsClick(object sender, RoutedEventArgs e) => _settings();

    private async void CopyClick(object sender, RoutedEventArgs e)
    {
        int revision = _revision;
        try
        {
            Clipboard.SetText(Result.Text);
            CopyButton.Content = "\uE73E";
            CopyButton.ToolTip = "복사했습니다";
        }
        catch (ExternalException)
        {
            CopyButton.Content = "\uE7BA";
            CopyButton.ToolTip = "클립보드가 사용 중입니다. 다시 눌러 주세요.";
        }
        await Task.Delay(1800);
        if (revision == _revision)
        {
            CopyButton.Content = "\uE8C8";
            CopyButton.ToolTip = "번역문 복사";
        }
    }
}
