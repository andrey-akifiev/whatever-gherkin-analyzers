using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;
using GherkinBackground = global::Gherkin.Ast.Background;
using GherkinRule = global::Gherkin.Ast.Rule;

namespace Whatever.Gherkin.Analyzers;

/// <summary>
/// Reports WEGA018 when a Background contains a When or Then step.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class BackgroundStepAnalyzer : DiagnosticAnalyzer
{
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
        ImmutableArray.Create(GherkinDiagnostics.BackgroundStepMustBeContext);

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
                    Check(context, file.Path, text, background, given);
                    break;
                case GherkinRule rule:
                    foreach (var nested in rule.Children)
                    {
                        if (nested is GherkinBackground nestedBackground)
                        {
                            Check(context, file.Path, text, nestedBackground, given);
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
        GherkinBackground background,
        string given)
    {
        foreach (var step in background.Steps ?? Array.Empty<global::Gherkin.Ast.Step>())
        {
            if (step.KeywordType is not (global::Gherkin.StepKeywordType.Action or global::Gherkin.StepKeywordType.Outcome)
                || !GherkinLocations.TryKeywordSpan(text, step, out var span, out var keyword))
            {
                continue;
            }

            context.ReportDiagnostic(Diagnostic.Create(
                GherkinDiagnostics.BackgroundStepMustBeContext,
                Location.Create(path, span, text.Lines.GetLinePositionSpan(span)),
                ImmutableDictionary<string, string?>.Empty.Add(GherkinDiagnostics.KeywordProperty, given),
                keyword));
        }
    }
}
