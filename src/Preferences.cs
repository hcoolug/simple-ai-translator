using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using SimpleAITranslator.Gemini;

namespace SimpleAITranslator;

internal sealed record Preferences
{
    [JsonIgnore] public string ApiKey { get; init; } = "";
    public string ModelId { get; init; } = "";
    public Effort Effort { get; init; } = Effort.Auto;
    public string Language { get; init; } = "한국어";
    public int CloseSeconds { get; init; }
    [JsonIgnore] public bool Ready => !string.IsNullOrWhiteSpace(ApiKey) && !string.IsNullOrWhiteSpace(ModelId);

    public static readonly string[] Languages =
    [
        "한국어", "영어", "일본어", "중국어(간체)", "중국어(번체)", "스페인어", "프랑스어",
        "독일어", "이탈리아어", "포르투갈어", "러시아어", "베트남어", "태국어", "인도네시아어",
        "아랍어", "힌디어", "네덜란드어", "폴란드어", "튀르키예어", "우크라이나어"
    ];
}

internal sealed class PreferenceStore(string path)
{
    private sealed record SavedProfile(Preferences Settings, byte[] ProtectedKey);

    public static PreferenceStore ForCurrentUser() => new(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "SimpleAITranslator", "settings.json"));

    public Preferences Load()
    {
        if (!File.Exists(path))
            return new();

        var profile = JsonSerializer.Deserialize<SavedProfile>(File.ReadAllBytes(path));
        if (profile?.Settings is not { } settings || profile.ProtectedKey is null ||
            !Preferences.Languages.Contains(settings.Language) || !Enum.IsDefined(settings.Effort) ||
            settings.CloseSeconds is not (0 or 15 or 30 or 60) || settings.ModelId is null)
            throw new InvalidDataException();

        if (profile.ProtectedKey.Length == 0)
            return settings;
        var bytes = ProtectedData.Unprotect(profile.ProtectedKey, null, DataProtectionScope.CurrentUser);
        try { return settings with { ApiKey = Encoding.UTF8.GetString(bytes) }; }
        finally { CryptographicOperations.ZeroMemory(bytes); }
    }

    public void Save(Preferences settings)
    {
        byte[] key = [];
        if (settings.ApiKey.Length > 0)
        {
            var bytes = Encoding.UTF8.GetBytes(settings.ApiKey);
            try { key = ProtectedData.Protect(bytes, null, DataProtectionScope.CurrentUser); }
            finally { CryptographicOperations.ZeroMemory(bytes); }
        }

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + ".tmp";
        File.WriteAllBytes(temp, JsonSerializer.SerializeToUtf8Bytes(new SavedProfile(settings, key)));
        File.Move(temp, path, overwrite: true);
    }
}
