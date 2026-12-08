using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;
using GherkinRule = global::Gherkin.Ast.Rule;
using GherkinScenario = global::Gherkin.Ast.Scenario;
using GherkinTag = global::Gherkin.Ast.Tag;

namespace Whatever.Gherkin.Analyzers;

/// <summary>
/// Reports WEGA017 when a tag is repeated in the same Feature, Rule, Scenario, or Examples list.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class DuplicateTagAnalyzer : DiagnosticAnalyzer
{
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
        ImmutableArray.Create(GherkinDiagnostics.TagMustNotBeDuplicated);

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

        Check(context, file.Path, text, feature.Tags);
        foreach (var child in feature.Children)
        {
            switch (child)
            {
                case GherkinScenario scenario:
                    CheckScenario(context, file.Path, text, scenario);
                    break;
                case GherkinRule rule:
                    Check(context, file.Path, text, rule.Tags);
                    foreach (var nested in rule.Children)
                    {
                        if (nested is GherkinScenario nestedScenario)
                        {
                            CheckScenario(context, file.Path, text, nestedScenario);
                        }
                    }

                    break;
            }
        }
    }

    private static void CheckScenario(
        AdditionalFileAnalysisContext context,
        string path,
        SourceText text,
        GherkinScenario scenario)
    {
        Check(context, path, text, scenario.Tags);
        foreach (var examples in scenario.Examples ?? Array.Empty<global::Gherkin.Ast.Examples>())
        {
            Check(context, path, text, examples.Tags);
        }
    }

    private static void Check(
        AdditionalFileAnalysisContext context,
        string path,
        SourceText text,
        IEnumerable<GherkinTag>? tags)
    {
        if (tags is null)
        {
            return;
        }

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var tag in tags)
        {
            if (!GherkinLocations.TryTagSpan(text, tag, out var span, out var token))
            {
                continue;
            }

            if (!seen.Add(token))
            {
                context.ReportDiagnostic(Diagnostic.Create(
                    GherkinDiagnostics.TagMustNotBeDuplicated,
                    Location.Create(path, span, text.Lines.GetLinePositionSpan(span)),
                    token));
            }
        }
    }
}
