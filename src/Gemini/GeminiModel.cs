using System;
using System.Collections.Generic;
using System.Linq;

namespace SimpleAITranslator.Gemini;

internal sealed record GeminiModel(string Id, string DisplayName, bool Thinking);

internal enum Effort { Auto, Minimal, Low, Medium, High, XHigh }

internal static class EffortOptions
{
    public static string Label(Effort effort) => effort switch
    {
        Effort.Minimal => "최소", Effort.Low => "낮음", Effort.Medium => "중간",
        Effort.High => "높음", Effort.XHigh => "매우 높음", _ => "자동"
    };

    // Models.get reports whether thinking is supported, but not its valid levels.
    // https://aistudio.google.com/docs/thinking#thinking-levels
    public static IReadOnlyList<Effort> ForModel(GeminiModel model)
    {
        if (!model.Thinking)
            return [Effort.Auto];

        var id = model.Id;
        if (id.StartsWith("gemini-3-pro", StringComparison.Ordinal))
            return [Effort.Auto, Effort.Low, Effort.High];
        if (id is "gemini-helium" or "gemini-4-helium")
            return [Effort.Auto, Effort.Minimal, Effort.Low, Effort.Medium, Effort.High, Effort.XHigh];
        if (id is "gemini-4-neon" or "gemini-4-hydrogen")
            return [Effort.Auto, Effort.Low, Effort.Medium, Effort.High, Effort.XHigh];
        if (id.StartsWith("gemini-3-flash", StringComparison.Ordinal) ||
            id.StartsWith("gemini-3.1-flash-lite", StringComparison.Ordinal) ||
            id.StartsWith("gemini-3.5-flash", StringComparison.Ordinal) ||
            id.StartsWith("gemini-3.6-flash", StringComparison.Ordinal))
            return [Effort.Auto, Effort.Minimal, Effort.Low, Effort.Medium, Effort.High];

        return [Effort.Auto, Effort.Low, Effort.Medium, Effort.High];
    }

    public static object? GenerationConfig(GeminiModel model, Effort effort)
    {
        // Let the service pick its default, including on new or non-thinking models.
        if (effort == Effort.Auto)
            return null;
        if (!ForModel(model).Contains(effort))
            throw GeminiException.UnsupportedEffort();

        if (model.Id.StartsWith("gemini-2.5-", StringComparison.Ordinal))
        {
            int thinkingBudget = effort switch
            {
                Effort.Low => 1024,
                Effort.Medium => 4096,
                Effort.High => 8192,
                _ => throw GeminiException.UnsupportedEffort()
            };
            return new { thinkingConfig = new { thinkingBudget } };
        }

        return new { thinkingConfig = new { thinkingLevel = effort.ToString().ToUpperInvariant() } };
    }
}
