using System.Collections.Concurrent;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;
using GherkinLocation = global::Gherkin.Ast.Location;

namespace Whatever.Gherkin.Analyzers;

/// <summary>
/// Reports WEGA007 when a Gherkin keyword is not written with the capitalization from the feature language.
/// Given, When, Then, And, But, Feature, Scenario, and the other keywords are recognized even when the
/// rest of the file cannot be parsed.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class KeywordCapitalizationAnalyzer : DiagnosticAnalyzer
{
    private static readonly ConcurrentDictionary<string, string[]> KeywordsByLanguage =
        new(StringComparer.OrdinalIgnoreCase);

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
        ImmutableArray.Create(GherkinDiagnostics.KeywordMustBeCapitalized);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterAdditionalFileAction(AnalyzeAdditionalFile);
    }

    private static void AnalyzeAdditionalFile(AdditionalFileAnalysisContext context)
    {
        var file = context.AdditionalFile;
        if (!file.Path.EndsWith(".feature", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var text = file.GetText(context.CancellationToken);
        if (text is null || text.Length == 0)
        {
            return;
        }

        var keywords = KeywordsByLanguage.GetOrAdd(ReadLanguage(text), BuildKeywords);
        var inDocString = false;
        var delimiter = "\"\"\"";
        foreach (var line in text.Lines)
        {
            var lineText = text.ToString(line.Span);
            var indent = LeadingLength(lineText);
            var content = lineText.Substring(indent);
            var trimmed = content.Trim();
            if (inDocString)
            {
                if (trimmed.StartsWith(delimiter, StringComparison.Ordinal)
                    && trimmed.Substring(delimiter.Length).Trim().Length == 0)
                {
                    inDocString = false;
                }

                continue;
            }

            if (trimmed.StartsWith("\"\"\"", StringComparison.Ordinal) || trimmed.StartsWith("```", StringComparison.Ordinal))
            {
                delimiter = trimmed.StartsWith("```", StringComparison.Ordinal) ? "```" : "\"\"\"";
                inDocString = true;
                continue;
            }

            if (trimmed.Length == 0 || trimmed[0] is '#' or '@' or '|')
            {
                continue;
            }

            if (!TryMatch(content, keywords, out var actual, out var canonical)
                || string.Equals(actual, canonical, StringComparison.Ordinal))
            {
                continue;
            }

            var span = new TextSpan(line.Start + indent, actual.Length);
            context.ReportDiagnostic(Diagnostic.Create(
                GherkinDiagnostics.KeywordMustBeCapitalized,
                Location.Create(file.Path, span, text.Lines.GetLinePositionSpan(span)),
                ImmutableDictionary<string, string?>.Empty.Add(GherkinDiagnostics.KeywordProperty, canonical),
                actual,
                canonical));
        }
    }

    private static string ReadLanguage(SourceText text)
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
            if (comment.StartsWith("language:", StringComparison.OrdinalIgnoreCase))
            {
                var language = comment.Substring("language:".Length).Trim();
                if (language.Length > 0)
                {
                    return language;
                }
            }
        }

        return "en";
    }

    private static string[] BuildKeywords(string language)
    {
        var provider = new global::Gherkin.GherkinDialectProvider();
        global::Gherkin.GherkinDialect dialect;
        try
        {
            dialect = provider.GetDialect(language, new GherkinLocation(1, 1));
        }
        catch (Exception)
        {
            dialect = provider.DefaultDialect;
        }

        var keywords = new List<string>();
        Add(dialect.FeatureKeywords);
        Add(dialect.RuleKeywords);
        Add(dialect.BackgroundKeywords);
        Add(dialect.ScenarioKeywords);
        Add(dialect.ScenarioOutlineKeywords);
        Add(dialect.ExamplesKeywords);
        Add(dialect.StepKeywords);
        return keywords
            .Select(keyword => keyword.TrimEnd())
            .Where(keyword => keyword.Any(char.IsLetter))
            .Distinct(StringComparer.Ordinal)
            .OrderByDescending(keyword => keyword.Length)
            .ToArray();

        void Add(string[]? values)
        {
            if (values is not null)
            {
                keywords.AddRange(values);
            }
        }
    }

    private static bool TryMatch(string content, string[] keywords, out string actual, out string canonical)
    {
        foreach (var keyword in keywords)
        {
            if (content.Length < keyword.Length
                || !content.StartsWith(keyword, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (content.Length > keyword.Length && char.IsLetterOrDigit(content[keyword.Length]))
            {
                continue;
            }

            actual = content.Substring(0, keyword.Length);
            canonical = keyword;
            return true;
        }

        actual = string.Empty;
        canonical = string.Empty;
        return false;
    }

    private static int LeadingLength(string lineText)
    {
        var index = 0;
        while (index < lineText.Length && lineText[index] is ' ' or '\t')
        {
            index++;
        }

        return index;
    }
}
