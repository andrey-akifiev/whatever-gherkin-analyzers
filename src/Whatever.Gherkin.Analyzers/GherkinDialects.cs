using System.Collections.Concurrent;
using Microsoft.CodeAnalysis.Text;
using GherkinLocation = global::Gherkin.Ast.Location;

namespace Whatever.Gherkin.Analyzers;

/// <summary>
/// Cached Gherkin dialects. Unknown languages fall back to English.
/// Step keywords from the dialect include a trailing space; structural keywords do not.
/// </summary>
internal static class GherkinDialects
{
    private static readonly ConcurrentDictionary<string, global::Gherkin.GherkinDialect> Dialects =
        new(StringComparer.OrdinalIgnoreCase);

    public static global::Gherkin.GherkinDialect For(string? language)
    {
        var key = language is { Length: > 0 } name && !string.IsNullOrWhiteSpace(name) ? name.Trim() : "en";
        return Dialects.GetOrAdd(key, static languageKey =>
        {
            var provider = new global::Gherkin.GherkinDialectProvider();
            try
            {
                return provider.GetDialect(languageKey, new GherkinLocation(1, 1));
            }
            catch (Exception)
            {
                return provider.DefaultDialect;
            }
        });
    }

    public static string ReadLanguage(SourceText text)
    {
        foreach (var line in text.Lines)
        {
            var trimmed = text.ToString(line.Span).Trim();
            if (trimmed.Length == 0)
            {
                continue;
            }

            if (!trimmed.StartsWith("#", StringComparison.Ordinal))
            {
                break;
            }

            var comment = trimmed.Substring(1).TrimStart();
            if (!comment.StartsWith("language:", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var language = comment.Substring("language:".Length).Trim();
            if (language.Length > 0)
            {
                return language;
            }
        }

        return "en";
    }

    public static string Given(string? language)
    {
        foreach (var keyword in For(language).GivenStepKeywords ?? Array.Empty<string>())
        {
            var trimmed = keyword.Trim();
            if (trimmed.Any(char.IsLetter))
            {
                return trimmed;
            }
        }

        return "Given";
    }

    public static bool IsOutline(string? language, string? keyword)
    {
        if (keyword is not { Length: > 0 } keywordText || string.IsNullOrWhiteSpace(keywordText))
        {
            return false;
        }

        var trimmed = keywordText.Trim();
        foreach (var candidate in For(language).ScenarioOutlineKeywords ?? Array.Empty<string>())
        {
            if (string.Equals(candidate.Trim(), trimmed, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    public static bool IsExamplesLine(string? language, string trimmed) =>
        StartsWithAny(trimmed, For(language).ExamplesKeywords);

    public static bool IsBlockReset(string? language, string trimmed)
    {
        var dialect = For(language);
        return StartsWithAny(trimmed, dialect.FeatureKeywords)
            || StartsWithAny(trimmed, dialect.RuleKeywords)
            || StartsWithAny(trimmed, dialect.BackgroundKeywords)
            || StartsWithAny(trimmed, dialect.ScenarioKeywords)
            || StartsWithAny(trimmed, dialect.ScenarioOutlineKeywords)
            || StartsWithAny(trimmed, dialect.StepKeywords);
    }

    private static bool StartsWithAny(string trimmed, string[]? keywords)
    {
        if (keywords is null)
        {
            return false;
        }

        foreach (var keyword in keywords)
        {
            var name = keyword.Trim();
            if (name.Length == 0)
            {
                continue;
            }

            if (string.Equals(trimmed, name, StringComparison.Ordinal))
            {
                return true;
            }

            if (trimmed.StartsWith(name, StringComparison.Ordinal)
                && trimmed.Length > name.Length
                && !char.IsLetterOrDigit(trimmed[name.Length]))
            {
                return true;
            }
        }

        return false;
    }
}
