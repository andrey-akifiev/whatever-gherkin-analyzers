using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;
using GherkinBackground = global::Gherkin.Ast.Background;
using GherkinLocation = global::Gherkin.Ast.Location;
using GherkinRule = global::Gherkin.Ast.Rule;
using GherkinScenario = global::Gherkin.Ast.Scenario;
using GherkinStep = global::Gherkin.Ast.Step;

namespace Whatever.Gherkin.Analyzers;

/// <summary>
/// Reports WEGA009 when a When step appears after a Then step in the same scenario or background.
/// And and But continue the previous keyword, so a When after Then And is still after Then.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class WhenAfterThenAnalyzer : DiagnosticAnalyzer
{
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
        ImmutableArray.Create(GherkinDiagnostics.WhenMustNotFollowThen);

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
            case GherkinBackground background:
                CheckSteps(context, path, text, background.Steps, andKeyword);
                break;
            case GherkinScenario scenario:
                CheckSteps(context, path, text, scenario.Steps, andKeyword);
                break;
            case GherkinRule rule:
                foreach (var nested in rule.Children)
                {
                    Walk(context, path, text, nested, andKeyword);
                }

                break;
        }
    }

    private static void CheckSteps(
        AdditionalFileAnalysisContext context,
        string path,
        SourceText text,
        IEnumerable<GherkinStep> steps,
        string andKeyword)
    {
        var seenThen = false;
        foreach (var step in steps)
        {
            if (step.KeywordType == global::Gherkin.StepKeywordType.Outcome)
            {
                seenThen = true;
                continue;
            }

            if (!seenThen || step.KeywordType != global::Gherkin.StepKeywordType.Action)
            {
                continue;
            }

            if (step.Location.Line <= 0 || step.Location.Line > text.Lines.Count)
            {
                continue;
            }

            var keyword = (step.Keyword ?? string.Empty).TrimEnd();
            if (keyword.Length == 0)
            {
                continue;
            }

            var line = text.Lines[step.Location.Line - 1];
            var start = line.Start + Math.Max(0, step.Location.Column - 1);
            if (start < line.Start || start + keyword.Length > line.End)
            {
                continue;
            }

            var span = new TextSpan(start, keyword.Length);
            context.ReportDiagnostic(Diagnostic.Create(
                GherkinDiagnostics.WhenMustNotFollowThen,
                Location.Create(path, span, text.Lines.GetLinePositionSpan(span)),
                ImmutableDictionary<string, string?>.Empty.Add(GherkinDiagnostics.KeywordProperty, andKeyword),
                step.Text ?? string.Empty));
        }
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
