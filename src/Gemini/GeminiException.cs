using System;

namespace SimpleAITranslator.Gemini;

internal sealed class GeminiException(string title, string message) : Exception(message)
{
    public string Title { get; } = title;

    public static GeminiException InvalidKey() => new("API 키가 유효하지 않습니다",
        "설정에서 Gemini API 키를 확인하거나 Google AI Studio에서 새 키를 발급받아 주세요.");

    public static GeminiException ModelUnavailable() => new("선택한 모델을 사용할 수 없습니다",
        "설정에서 모델 목록을 새로 고친 뒤 번역에 사용할 다른 모델을 선택해 주세요.");

    public static GeminiException UnsupportedEffort() => new("지원하지 않는 추론 강도입니다",
        "설정에서 이 모델의 추론 강도를 ‘자동’으로 바꾸거나 다른 모델을 선택해 주세요.");

    public static GeminiException InvalidResponse() => new("Gemini 응답을 읽을 수 없습니다",
        "잠시 후 다시 시도해 주세요.");

    public static GeminiException FromHttp(int status, string body)
    {
        // Google can include input values in an error. Only display our own messages.
        bool Has(string fragment) => body.Contains(fragment, StringComparison.OrdinalIgnoreCase);
        if (status == 401 || Has("API_KEY_INVALID") || Has("API_KEY_EXPIRED") ||
            Has("API_KEY_REVOKED") || Has("API_KEY_NOT_FOUND") || Has("reported as leaked") ||
            (Has("API key") && (Has("not valid") || Has("invalid") || Has("expired"))))
            return InvalidKey();
        if (status == 400 && Has("thinking"))
            return UnsupportedEffort();
        if (status is 404 or 410 || Has("model_not_found") || Has("model_not_supported") ||
            (status is 400 or 403 && Has("model") &&
             (Has("not found") || Has("not supported") || Has("not available") ||
              Has("no longer") || Has("retired") || Has("not have access"))))
            return ModelUnavailable();

        return status switch
        {
            402 => new("Gemini 결제 상태를 확인해 주세요", "Google AI Studio에서 프로젝트 잔액을 확인해 주세요."),
            403 => new("API 키 또는 모델에 접근 권한이 없습니다",
                "Gemini API 키의 제한과 프로젝트 권한을 확인하거나 설정에서 다른 모델을 선택해 주세요."),
            413 => new("선택한 글이 너무 깁니다", "번역할 부분을 짧게 나눠 선택해 주세요."),
            429 => new("Gemini 사용 한도에 도달했습니다",
                "잠시 후 다시 시도하거나 Google AI Studio에서 프로젝트의 할당량을 확인해 주세요."),
            400 when Has("failed_precondition") => new("Gemini 이용 조건을 확인해 주세요",
                "Google AI Studio에서 서비스 가능 지역과 프로젝트 결제 설정을 확인해 주세요."),
            400 => new("Gemini가 요청을 처리하지 못했습니다",
                "설정에서 모델과 추론 강도를 확인하거나 더 짧은 글로 다시 시도해 주세요."),
            503 => new("Gemini 서비스가 일시적으로 혼잡합니다",
                "현재 요청을 처리할 수 없습니다. 잠시 후 같은 추론 강도로 다시 시도해 주세요. (HTTP 503)"),
            >= 500 => new("Gemini 서비스가 응답하지 않습니다", $"잠시 후 다시 시도해 주세요. (HTTP {status})"),
            _ => new("Gemini에 연결할 수 없습니다", $"네트워크 연결을 확인한 뒤 다시 시도해 주세요. (HTTP {status})")
        };
    }
}
