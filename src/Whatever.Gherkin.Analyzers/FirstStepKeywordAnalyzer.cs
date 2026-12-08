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
/// Reports WEGA013 when the first step of a scenario or background is And or But.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class FirstStepKeywordAnalyzer : DiagnosticAnalyzer
{
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
        ImmutableArray.Create(GherkinDiagnostics.FirstStepMustBeGivenWhenOrThen);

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

        var given = GherkinDialects.Given(feature.Language);
        foreach (var child in feature.Children)
        {
            switch (child)
            {
                case GherkinBackground background:
                    Check(context, file.Path, text, background.Steps, "background", given);
                    break;
                case GherkinScenario scenario:
                    Check(context, file.Path, text, scenario.Steps, "scenario", given);
                    break;
                case GherkinRule rule:
                    foreach (var nested in rule.Children)
                    {
                        switch (nested)
                        {
                            case GherkinBackground background:
                                Check(context, file.Path, text, background.Steps, "background", given);
                                break;
                            case GherkinScenario scenario:
                                Check(context, file.Path, text, scenario.Steps, "scenario", given);
                                break;
                        }
                    }

                    break;
            }
        }
    }

    private static void Check(
        AdditionalFileAnalysisContext context,
        string path,
        SourceText text,
        IEnumerable<GherkinStep>? steps,
        string block,
        string given)
    {
        var step = steps?.FirstOrDefault();
        if (step is null
            || step.KeywordType != global::Gherkin.StepKeywordType.Conjunction
            || !GherkinLocations.TryKeywordSpan(text, step, out var span, out var keyword))
        {
            return;
        }

        context.ReportDiagnostic(Diagnostic.Create(
            GherkinDiagnostics.FirstStepMustBeGivenWhenOrThen,
            Location.Create(path, span, text.Lines.GetLinePositionSpan(span)),
            ImmutableDictionary<string, string?>.Empty.Add(GherkinDiagnostics.KeywordProperty, given),
            keyword,
            block));
    }
}
