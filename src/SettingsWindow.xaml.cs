using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using SimpleAITranslator.Gemini;

namespace SimpleAITranslator;

public partial class SettingsWindow : Window
{
    private sealed record Choice<T>(T Value, string Label);
    private readonly GeminiClient _client;
    private readonly Preferences _saved;
    private readonly Action<Preferences> _save;
    private CancellationTokenSource? _refresh;

    internal SettingsWindow(GeminiClient client, Preferences saved, Action<Preferences> save, bool failedLoad = false)
    {
        _client = client;
        _saved = saved;
        _save = save;
        InitializeComponent();
        MaxHeight = Math.Max(320, SystemParameters.WorkArea.Height - 24);
        LanguageInput.ItemsSource = Preferences.Languages;
        LanguageInput.SelectedItem = saved.Language;
        CloseInput.ItemsSource = new Choice<int>[]
        {
            new(0, "X를 누를 때까지 유지"), new(15, "15초 후 자동 닫기"),
            new(30, "30초 후 자동 닫기"), new(60, "1분 후 자동 닫기")
        };
        CloseInput.SelectedValue = saved.CloseSeconds;
        KeyInput.Password = saved.ApiKey;
        ResetModels();
        if (failedLoad)
            SetStatus("저장한 설정을 읽지 못했습니다. API 키와 모델을 다시 설정해 주세요.", "Error");

        Loaded += async (_, _) =>
        {
            if (saved.ApiKey.Length > 0)
                await RefreshAsync();
            else
                KeyInput.Focus();
        };
        Closed += (_, _) => CancelRefresh();
    }

    private string ApiKey => KeyInput.Password.Trim();

    private void CancelRefresh()
    {
        _refresh?.Cancel();
        _refresh = null;
    }

    private void KeyChanged(object sender, RoutedEventArgs e)
    {
        if (IsInitialized)
            ResetModels();
    }

    private void ResetModels()
    {
        CancelRefresh();
        ModelInput.ItemsSource = null;
        ModelInput.IsEnabled = false;
        ModelInput.Tag = "모델을 불러오세요";
        bool empty = ApiKey.Length == 0;
        KeyHint.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
        RefreshButton.IsEnabled = !empty;
        RefreshCaption.Text = "모델 불러오기";
        SaveButton.IsEnabled = empty && _saved.Ready;
        SetStatus(empty && _saved.Ready ? "저장하면 기존 API 키와 모델 설정이 삭제됩니다." :
            "모델 불러오기를 누르면 키를 확인하고 최신 목록을 가져옵니다.");
    }

    private void SetStatus(string message, string color = "Subtle")
    {
        Status.Text = message;
        Status.Foreground = (Brush)FindResource(color);
    }

    private async void RefreshClick(object sender, RoutedEventArgs e) => await RefreshAsync();

    private async Task RefreshAsync()
    {
        CancelRefresh();
        using var refresh = new CancellationTokenSource();
        _refresh = refresh;
        var modelId = (ModelInput.SelectedItem as GeminiModel)?.Id ?? _saved.ModelId;
        var effort = EffortInput.SelectedValue is Effort current ? current : _saved.Effort;
        ModelInput.IsEnabled = EffortInput.IsEnabled = RefreshButton.IsEnabled = SaveButton.IsEnabled = false;
        SetStatus("Gemini에서 사용 가능한 모델을 확인하고 있습니다.");
        try
        {
            var models = await _client.ListModelsAsync(ApiKey, refresh.Token);
            if (refresh.IsCancellationRequested) return;
            ModelInput.SelectedIndex = -1;
            ModelInput.ItemsSource = models;
            ModelInput.IsEnabled = models.Count > 0;
            ModelInput.Tag = models.Count > 0 ? "모델을 선택하세요" : "사용 가능한 모델 없음";
            RefreshCaption.Text = "목록 새로 고침";
            if (models.Count == 0)
                SetStatus("이 키로 사용할 수 있는 텍스트 번역 모델이 없습니다.", "Error");
            else if (modelId != "" && !models.Any(m => m.Id == modelId))
                SetStatus($"‘{modelId}’ 모델을 찾지 못했습니다. 새 모델을 선택해 주세요.", "Error");
            else
            {
                SetStatus($"연결됨  ·  번역 모델 {models.Count}개", "Teal");
                if (modelId != "")
                {
                    var model = models.First(m => m.Id == modelId);
                    ModelInput.SelectedItem = model;
                    if (EffortOptions.ForModel(model).Contains(effort))
                        EffortInput.SelectedValue = effort;
                    else
                        SetStatus("이전 추론 강도를 지원하지 않아 자동으로 표시합니다. 확인 후 저장해 주세요.", "Error");
                }
            }
        }
        catch (Exception ex)
        {
            if (refresh.IsCancellationRequested) return;
            ModelInput.ItemsSource = null;
            ModelInput.Tag = "연결을 확인하세요";
            SetStatus(ex is GeminiException error ? error.Title + ". " + error.Message :
                "목록을 불러오지 못했습니다. 연결을 확인하고 다시 시도해 주세요.", "Error");
        }
        finally
        {
            if (_refresh == refresh)
            {
                _refresh = null;
                RefreshButton.IsEnabled = true;
                SaveButton.IsEnabled = ModelInput.SelectedItem != null;
            }
        }
    }

    private void ModelChanged(object sender, SelectionChangedEventArgs e)
    {
        var model = ModelInput.SelectedItem as GeminiModel;
        SaveButton.IsEnabled = model != null && _refresh == null;
        EffortInput.ItemsSource = model == null ? null : EffortOptions.ForModel(model)
            .Select(value => new Choice<Effort>(value, EffortOptions.Label(value))).ToArray();
        EffortInput.IsEnabled = EffortInput.Items.Count > 1;
        EffortInput.ToolTip = EffortInput.IsEnabled ? "자동은 모델 자체의 기본 설정을 사용합니다." : "모델 기본 설정을 사용합니다.";
        if (model != null)
        {
            EffortInput.SelectedValue = Effort.Auto;
            SetStatus($"연결됨  ·  번역 모델 {ModelInput.Items.Count}개", "Teal");
        }
    }

    private void SaveClick(object sender, RoutedEventArgs e)
    {
        try
        {
            _save(new Preferences
            {
                ApiKey = ApiKey,
                ModelId = (ModelInput.SelectedItem as GeminiModel)?.Id ?? "",
                Effort = EffortInput.SelectedValue is Effort value ? value : Effort.Auto,
                Language = (string)LanguageInput.SelectedItem,
                CloseSeconds = (int)CloseInput.SelectedValue
            });
        }
        catch (Exception)
        {
            SetStatus("설정을 저장하지 못했습니다. Windows 계정과 로컬 폴더의 쓰기 권한을 확인해 주세요.", "Error");
            return;
        }
        Close();
    }

    private void CancelClick(object sender, RoutedEventArgs e) => Close();

    private void KeyLinkClick(object sender, RoutedEventArgs e)
    {
        try { Process.Start(new ProcessStartInfo("https://aistudio.google.com/apikey") { UseShellExecute = true }); }
        catch (Win32Exception) { SetStatus("브라우저에서 https://aistudio.google.com/apikey 를 열어 주세요.", "Error"); }
    }
}
