using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;
using GherkinLocation = global::Gherkin.Ast.Location;
using GherkinRule = global::Gherkin.Ast.Rule;
using GherkinScenario = global::Gherkin.Ast.Scenario;
using GherkinStep = global::Gherkin.Ast.Step;

namespace Whatever.Gherkin.Analyzers;

/// <summary>
/// Reports WEGA010 when a Scenario or Scenario Outline uses Given, When, or Then more than once.
/// And and But may be repeated. The code fix rewrites each extra keyword as And.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class RepeatedStepKeywordAnalyzer : DiagnosticAnalyzer
{
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
        ImmutableArray.Create(GherkinDiagnostics.StepKeywordMustNotBeRepeated);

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

        var read = GherkinFeatureReader.Read(file, context.CancellationToken);
        if (read.Text is not { } text || read.Feature is not { } feature)
        {
            return;
        }

        var andKeyword = AndKeyword(feature.Language);
        foreach (var child in feature.Children)
        {
            Walk(context, file.Path, text, child, andKeyword);
        }
    }

    private static void Walk(
        AdditionalFileAnalysisContext context,
        string path,
        SourceText text,
        global::Gherkin.Ast.IHasLocation child,
        string andKeyword)
    {
        switch (child)
        {
            case GherkinScenario scenario:
                CheckScenario(context, path, text, scenario.Steps, andKeyword);
                break;
            case GherkinRule rule:
                foreach (var nested in rule.Children)
                {
                    Walk(context, path, text, nested, andKeyword);
                }

                break;
        }
    }

    private static void CheckScenario(
        AdditionalFileAnalysisContext context,
        string path,
        SourceText text,
        IEnumerable<GherkinStep> steps,
        string andKeyword)
    {
        var seenGiven = false;
        var seenWhen = false;
        var seenThen = false;
        foreach (var step in steps)
        {
            var repeated = step.KeywordType switch
            {
                global::Gherkin.StepKeywordType.Context => seenGiven,
                global::Gherkin.StepKeywordType.Action => seenWhen,
                global::Gherkin.StepKeywordType.Outcome => seenThen,
                _ => false,
            };
            switch (step.KeywordType)
            {
                case global::Gherkin.StepKeywordType.Context:
                    seenGiven = true;
                    break;
                case global::Gherkin.StepKeywordType.Action:
                    seenWhen = true;
                    break;
                case global::Gherkin.StepKeywordType.Outcome:
                    seenThen = true;
                    break;
            }

            if (!repeated || !TryKeywordSpan(text, step, out var span, out var keyword))
            {
                continue;
            }

            context.ReportDiagnostic(Diagnostic.Create(
                GherkinDiagnostics.StepKeywordMustNotBeRepeated,
                Location.Create(path, span, text.Lines.GetLinePositionSpan(span)),
                ImmutableDictionary<string, string?>.Empty.Add(GherkinDiagnostics.KeywordProperty, andKeyword),
                keyword));
        }
    }

    private static bool TryKeywordSpan(SourceText text, GherkinStep step, out TextSpan span, out string keyword)
    {
        span = default;
        keyword = (step.Keyword ?? string.Empty).TrimEnd();
        if (keyword.Length == 0 || step.Location.Line <= 0 || step.Location.Line > text.Lines.Count)
        {
            return false;
        }

        var line = text.Lines[step.Location.Line - 1];
        var start = line.Start + Math.Max(0, step.Location.Column - 1);
        if (start < line.Start || start + keyword.Length > line.End)
        {
            return false;
        }

        span = new TextSpan(start, keyword.Length);
        return true;
    }

    private static string AndKeyword(string? language)
    {
        var provider = new global::Gherkin.GherkinDialectProvider();
        try
        {
            var dialect = provider.GetDialect(
                string.IsNullOrWhiteSpace(language) ? "en" : language,
                new GherkinLocation(1, 1));
            foreach (var keyword in dialect.AndStepKeywords)
            {
                var trimmed = keyword.TrimEnd();
                if (trimmed.Any(char.IsLetter))
                {
                    return trimmed;
                }
            }
        }
        catch (Exception)
        {
            return "And";
        }

        return "And";
    }
}
