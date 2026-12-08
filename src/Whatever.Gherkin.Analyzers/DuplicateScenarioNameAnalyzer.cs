using System.Collections.Concurrent;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;
using GherkinRule = global::Gherkin.Ast.Rule;
using GherkinScenario = global::Gherkin.Ast.Scenario;

namespace Whatever.Gherkin.Analyzers;

/// <summary>
/// Reports WEGA014 when two scenarios in the project share a name.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class DuplicateScenarioNameAnalyzer : DiagnosticAnalyzer
{
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
        ImmutableArray.Create(GherkinDiagnostics.ScenarioNameMustBeUnique);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(start =>
        {
            var found = new ConcurrentBag<(string Path, string Name, TextSpan Span, LinePositionSpan LineSpan)>();
            start.RegisterAdditionalFileAction(fileContext => Collect(fileContext, found));
            start.RegisterCompilationEndAction(end => Report(end, found));
        });
    }

    private static void Collect(
        AdditionalFileAnalysisContext context,
        ConcurrentBag<(string Path, string Name, TextSpan Span, LinePositionSpan LineSpan)> found)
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
            switch (child)
            {
                case GherkinScenario scenario:
                    Add(found, file.Path, text, scenario);
                    break;
                case GherkinRule rule:
                    foreach (var nested in rule.Children)
                    {
                        if (nested is GherkinScenario nestedScenario)
                        {
                            Add(found, file.Path, text, nestedScenario);
                        }
                    }

                    break;
            }
        }
    }

    private static void Add(
        ConcurrentBag<(string Path, string Name, TextSpan Span, LinePositionSpan LineSpan)> found,
        string path,
        SourceText text,
        GherkinScenario scenario)
    {
        var name = scenario.Name ?? string.Empty;
        var location = GherkinFeatureReader.CreateTitleLocation(path, text, scenario.Location.Line, name);
        found.Add((path, name, location.SourceSpan, location.GetLineSpan().Span));
    }

    private static void Report(
        CompilationAnalysisContext context,
        ConcurrentBag<(string Path, string Name, TextSpan Span, LinePositionSpan LineSpan)> found)
    {
        foreach (var group in found.GroupBy(hit => hit.Name, StringComparer.Ordinal))
        {
            var ordered = group
                .OrderBy(hit => hit.Path, StringComparer.OrdinalIgnoreCase)
                .ThenBy(hit => hit.Span.Start)
                .ToArray();
            for (var index = 1; index < ordered.Length; index++)
            {
                var hit = ordered[index];
                context.ReportDiagnostic(Diagnostic.Create(
                    GherkinDiagnostics.ScenarioNameMustBeUnique,
                    Location.Create(hit.Path, hit.Span, hit.LineSpan),
                    hit.Name));
            }
        }
    }
}
