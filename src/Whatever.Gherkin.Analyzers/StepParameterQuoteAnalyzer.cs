using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;
using GherkinBackground = global::Gherkin.Ast.Background;
using GherkinRule = global::Gherkin.Ast.Rule;
using GherkinScenario = global::Gherkin.Ast.Scenario;
using GherkinStep = global::Gherkin.Ast.Step;

namespace Whatever.Gherkin.Analyzers;

/// <summary>
/// Reports WEGA011 when a step definition accepts a string parameter and the feature writes it with single quotes.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class StepParameterQuoteAnalyzer : DiagnosticAnalyzer
{
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
        ImmutableArray.Create(GherkinDiagnostics.StringParameterMustUseDoubleQuotes);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(start =>
        {
            var patterns = StepParameterPatterns.Collect(start.Compilation);
            if (patterns.IsEmpty)
            {
                return;
            }

            start.RegisterAdditionalFileAction(fileContext => AnalyzeAdditionalFile(fileContext, patterns));
        });
    }

    private static void AnalyzeAdditionalFile(
        AdditionalFileAnalysisContext context,
        ImmutableArray<StepParameterPatterns.CompiledPattern> patterns)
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

        foreach (var child in feature.Children)
        {
            Walk(context, file.Path, text, patterns, child);
        }
    }

    private static void Walk(
        AdditionalFileAnalysisContext context,
        string path,
        SourceText text,
        ImmutableArray<StepParameterPatterns.CompiledPattern> patterns,
        global::Gherkin.Ast.IHasLocation child)
    {
        switch (child)
        {
            case GherkinBackground background:
                CheckSteps(context, path, text, patterns, background.Steps);
                break;
            case GherkinScenario scenario:
                CheckSteps(context, path, text, patterns, scenario.Steps);
                break;
            case GherkinRule rule:
                foreach (var nested in rule.Children)
                {
                    Walk(context, path, text, patterns, nested);
                }

                break;
        }
    }

    private static void CheckSteps(
        AdditionalFileAnalysisContext context,
        string path,
        SourceText text,
        ImmutableArray<StepParameterPatterns.CompiledPattern> patterns,
        IEnumerable<GherkinStep> steps)
    {
        foreach (var step in steps)
        {
            if (string.IsNullOrEmpty(step.Text)
                || !StepParameterPatterns.TryMatch(patterns, step.Text, out var match)
                || !TryStepTextStart(text, step, out var stepStart))
            {
                continue;
            }

            foreach (var number in match.Pattern.StringGroups)
            {
                if (number <= 0 || number >= match.Match.Groups.Count)
                {
                    continue;
                }

                var group = match.Match.Groups[number];
                if (!group.Success || group.Length < 2 || group.Value[0] != '\'' || group.Value[group.Length - 1] != '\'')
                {
                    continue;
                }

                var span = new TextSpan(stepStart + group.Index, group.Length);
                if (span.End > text.Length)
                {
                    continue;
                }

                context.ReportDiagnostic(Diagnostic.Create(
                    GherkinDiagnostics.StringParameterMustUseDoubleQuotes,
                    Location.Create(path, span, text.Lines.GetLinePositionSpan(span)),
                    group.Value));
            }
        }
    }

    private static bool TryStepTextStart(SourceText text, GherkinStep step, out int absoluteStart)
    {
        absoluteStart = 0;
        if (step.Location.Line <= 0 || step.Location.Line > text.Lines.Count || string.IsNullOrEmpty(step.Text))
        {
            return false;
        }

        var line = text.Lines[step.Location.Line - 1];
        var lineText = text.ToString(line.Span);
        var from = Math.Max(0, step.Location.Column - 1);
        var keyword = step.Keyword?.TrimEnd() ?? string.Empty;
        if (keyword.Length > 0
            && from + keyword.Length <= lineText.Length
            && string.Equals(lineText.Substring(from, keyword.Length), keyword, StringComparison.OrdinalIgnoreCase))
        {
            from += keyword.Length;
        }

        while (from < lineText.Length && lineText[from] is ' ' or '\t')
        {
            from++;
        }

        if (from + step.Text.Length <= lineText.Length
            && string.Equals(lineText.Substring(from, step.Text.Length), step.Text, StringComparison.Ordinal))
        {
            absoluteStart = line.Start + from;
            return true;
        }

        var found = lineText.IndexOf(step.Text, StringComparison.Ordinal);
        if (found < 0)
        {
            return false;
        }

        absoluteStart = line.Start + found;
        return true;
    }
}
