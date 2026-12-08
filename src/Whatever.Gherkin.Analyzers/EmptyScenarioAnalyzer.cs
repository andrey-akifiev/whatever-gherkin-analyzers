using System.Collections.Immutable;
using System.Globalization;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using GherkinRule = global::Gherkin.Ast.Rule;
using GherkinScenario = global::Gherkin.Ast.Scenario;

namespace Whatever.Gherkin.Analyzers;

/// <summary>
/// Reports WEGA012 when a Scenario or Scenario Outline has no steps.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class EmptyScenarioAnalyzer : DiagnosticAnalyzer
{
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
        ImmutableArray.Create(GherkinDiagnostics.ScenarioMustContainAStep);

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
                case GherkinScenario scenario:
                    Check(context, file.Path, text, scenario, given);
                    break;
                case GherkinRule rule:
                    foreach (var nested in rule.Children)
                    {
                        if (nested is GherkinScenario nestedScenario)
                        {
                            Check(context, file.Path, text, nestedScenario, given);
                        }
                    }

                    break;
            }
        }
    }

    private static void Check(
        AdditionalFileAnalysisContext context,
        string path,
        Microsoft.CodeAnalysis.Text.SourceText text,
        GherkinScenario scenario,
        string given)
    {
        if (scenario.Steps?.Any() == true)
        {
            return;
        }

        var lineIndex = scenario.Location.Line - 1 + GherkinLocations.DescriptionLineCount(scenario.Description);
        if (lineIndex < 0)
        {
            lineIndex = 0;
        }

        if (lineIndex >= text.Lines.Count)
        {
            lineIndex = text.Lines.Count - 1;
        }

        var name = scenario.Name ?? string.Empty;
        var location = GherkinFeatureReader.CreateTitleLocation(path, text, scenario.Location.Line, name);
        var properties = ImmutableDictionary<string, string?>.Empty
            .Add(GherkinDiagnostics.KeywordProperty, given)
            .Add(GherkinDiagnostics.IndentProperty, GherkinLocations.BodyIndent(scenario.Location).ToString(CultureInfo.InvariantCulture))
            .Add(GherkinDiagnostics.InsertAtProperty, lineIndex.ToString(CultureInfo.InvariantCulture));
        context.ReportDiagnostic(Diagnostic.Create(
            GherkinDiagnostics.ScenarioMustContainAStep,
            location,
            properties,
            name));
    }
}
