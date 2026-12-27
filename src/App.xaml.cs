using System.ComponentModel;
using System.Drawing;
using System.Windows;
using SimpleAITranslator.Capture;
using SimpleAITranslator.Gemini;
using Forms = System.Windows.Forms;

namespace SimpleAITranslator;

public partial class App : Application
{
    private readonly PreferenceStore _store = PreferenceStore.ForCurrentUser();
    private readonly HttpClient _http = new(new HttpClientHandler { AllowAutoRedirect = false })
    {
        Timeout = TimeSpan.FromSeconds(90)
    };
    private Preferences _preferences = new();
    private bool _loadFailed;
    private GeminiClient _client = null!;
    private Forms.NotifyIcon? _tray;
    private Icon? _icon;
    private SelectionMonitor? _monitor;
    private TranslationWindow? _translation;
    private SettingsWindow? _settings;
    private EventWaitHandle? _activation;
    private RegisteredWaitHandle? _activationListener;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        _activation = new EventWaitHandle(false, EventResetMode.AutoReset,
            @"Local\SimpleAITranslator.ShowSettings.v1", out bool first);
        if (!first)
        {
            _activation.Set();
            Shutdown();
            return;
        }
        _activationListener = ThreadPool.RegisterWaitForSingleObject(_activation,
            (_, _) => Dispatcher.InvokeAsync(OpenSettings), null, Timeout.Infinite, false);

        _client = new GeminiClient(_http);
        try { _preferences = _store.Load(); }
        catch (Exception) { _loadFailed = true; }

        _monitor = new SelectionMonitor(Dispatcher);
        _monitor.Selected += OnSelected;
        try { _monitor.Start(); }
        catch (Win32Exception ex)
        {
            MessageBox.Show(ex.Message + "\n앱을 다시 실행해 주세요.", "Simple AI Translator", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
            return;
        }

        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("설정 열기", null, (_, _) => OpenSettings());
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("Simple AI Translator 종료", null, (_, _) => Shutdown());
        using var stream = GetResourceStream(new Uri("Assets/SimpleAITranslator.ico", UriKind.Relative)).Stream;
        using var source = new Icon(stream);
        _icon = new Icon(source, Forms.SystemInformation.SmallIconSize);
        _tray = new Forms.NotifyIcon
        {
            Text = "Simple AI Translator 실행 중  ·  Ctrl + C + C",
            Icon = _icon,
            ContextMenuStrip = menu,
            Visible = true
        };
        _tray.MouseClick += (_, args) =>
        {
            if (args.Button == Forms.MouseButtons.Left) OpenSettings();
        };
        if (!_preferences.Ready)
            OpenSettings();
    }

    private void OnSelected(SelectionSnapshot snapshot)
    {
        _translation ??= new TranslationWindow(_client, OpenSettings);
        _ = _translation.PresentAsync(snapshot, _preferences);
    }

    private void OpenSettings()
    {
        if (_translation != null)
            _translation.Topmost = false;
        if (_settings == null)
        {
            _settings = new SettingsWindow(_client, _preferences, Save, _loadFailed);
            _settings.Closed += (_, _) =>
            {
                _settings = null;
                if (_translation != null)
                    _translation.Topmost = true;
            };
            _settings.Show();
        }
        _settings.Activate();
    }

    private void Save(Preferences updated)
    {
        _store.Save(updated);
        _preferences = updated;
        _loadFailed = false;
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _monitor?.Dispose();
        _activationListener?.Unregister(null);
        _activation?.Dispose();
        if (_tray != null)
        {
            _tray.Visible = false;
            _tray.ContextMenuStrip?.Dispose();
            _tray.Dispose();
        }
        _icon?.Dispose();
        _http.Dispose();
        base.OnExit(e);
    }
}
