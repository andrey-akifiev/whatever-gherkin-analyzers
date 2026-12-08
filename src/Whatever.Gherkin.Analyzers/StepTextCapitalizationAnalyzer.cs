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
/// Reports WEGA008 when the text after a step keyword starts with a lowercase letter.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class StepTextCapitalizationAnalyzer : DiagnosticAnalyzer
{
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
        ImmutableArray.Create(GherkinDiagnostics.StepTextMustStartWithCapitalLetter);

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

        foreach (var child in feature.Children)
        {
            Walk(context, file.Path, text, child);
        }
    }

    private static void Walk(
        AdditionalFileAnalysisContext context,
        string path,
        SourceText text,
        global::Gherkin.Ast.IHasLocation child)
    {
        switch (child)
        {
            case GherkinBackground background:
                CheckSteps(context, path, text, background.Steps);
                break;
            case GherkinScenario scenario:
                CheckSteps(context, path, text, scenario.Steps);
                break;
            case GherkinRule rule:
                foreach (var nested in rule.Children)
                {
                    Walk(context, path, text, nested);
                }

                break;
        }
    }

    private static void CheckSteps(
        AdditionalFileAnalysisContext context,
        string path,
        SourceText text,
        IEnumerable<GherkinStep> steps)
    {
        foreach (var step in steps)
        {
            if (string.IsNullOrEmpty(step.Text)
                || !char.IsLetter(step.Text[0])
                || !char.IsLower(step.Text[0])
                || step.Location.Line <= 0
                || step.Location.Line > text.Lines.Count
                || !TryFindFirstLetter(text, step, out var index))
            {
                continue;
            }

            var line = text.Lines[step.Location.Line - 1];
            var span = new TextSpan(line.Start + index, 1);
            context.ReportDiagnostic(Diagnostic.Create(
                GherkinDiagnostics.StepTextMustStartWithCapitalLetter,
                Location.Create(path, span, text.Lines.GetLinePositionSpan(span)),
                step.Text));
        }
    }

    private static bool TryFindFirstLetter(SourceText text, GherkinStep step, out int index)
    {
        index = 0;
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

        if (from < lineText.Length && lineText[from] == step.Text[0])
        {
            index = from;
            return true;
        }

        var found = lineText.IndexOf(step.Text, StringComparison.Ordinal);
        if (found < 0)
        {
            return false;
        }

        index = found;
        return true;
    }
}
