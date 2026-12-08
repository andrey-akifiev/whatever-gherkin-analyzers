using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;
using GherkinRule = global::Gherkin.Ast.Rule;
using GherkinScenario = global::Gherkin.Ast.Scenario;

namespace Whatever.Gherkin.Analyzers;

/// <summary>
/// Reports WEGA015 when a Scenario Outline has no Examples table, no header, no data row, or a row whose width differs from the header.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class ScenarioOutlineExamplesAnalyzer : DiagnosticAnalyzer
{
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
        ImmutableArray.Create(GherkinDiagnostics.ScenarioOutlineExamplesMustBeComplete);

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
        if (read.Text is not { } text)
        {
            return;
        }

        var language = string.IsNullOrWhiteSpace(read.Feature?.Language)
            ? GherkinDialects.ReadLanguage(text)
            : read.Feature!.Language;
        if (read.Feature is { } feature)
        {
            foreach (var child in feature.Children)
            {
                switch (child)
                {
                    case GherkinScenario scenario:
                        CheckOutline(context, file.Path, text, language, scenario);
                        break;
                    case GherkinRule rule:
                        foreach (var nested in rule.Children)
                        {
                            if (nested is GherkinScenario nestedScenario)
                            {
                                CheckOutline(context, file.Path, text, language, nestedScenario);
                            }
                        }

                        break;
                }
            }
        }

        foreach (var table in GherkinTables.Scan(text, language))
        {
            if (!table.Examples || table.Rows.Count < 2)
            {
                continue;
            }

            var expected = table.Rows[0].Cells.Count;
            foreach (var row in table.Rows.Skip(1))
            {
                if (row.Cells.Count == expected)
                {
                    continue;
                }

                context.ReportDiagnostic(Diagnostic.Create(
                    GherkinDiagnostics.ScenarioOutlineExamplesMustBeComplete,
                    Location.Create(file.Path, row.Span, row.LineSpan),
                    "Examples row has " + row.Cells.Count + " " + CellWord(row.Cells.Count) + "; expected " + expected));
            }
        }
    }

    private static void CheckOutline(
        AdditionalFileAnalysisContext context,
        string path,
        SourceText text,
        string? language,
        GherkinScenario scenario)
    {
        if (!GherkinDialects.IsOutline(language, scenario.Keyword))
        {
            return;
        }

        var name = scenario.Name ?? string.Empty;
        var examples = scenario.Examples?.ToArray() ?? Array.Empty<global::Gherkin.Ast.Examples>();
        if (examples.Length == 0)
        {
            Report(context, path, text, scenario.Location.Line, name, "Scenario Outline '" + name + "' must have an Examples table");
            return;
        }

        foreach (var block in examples)
        {
            if (block.TableHeader is null || block.TableHeader.Cells.Count() == 0)
            {
                Report(context, path, text, block.Location.Line, name, "Scenario Outline '" + name + "' must have an Examples header");
                continue;
            }

            if (block.TableBody is null || !block.TableBody.Any())
            {
                Report(context, path, text, block.Location.Line, name, "Scenario Outline '" + name + "' must have an Examples row");
            }
        }
    }

    private static void Report(
        AdditionalFileAnalysisContext context,
        string path,
        SourceText text,
        int line,
        string name,
        string message)
    {
        context.ReportDiagnostic(Diagnostic.Create(
            GherkinDiagnostics.ScenarioOutlineExamplesMustBeComplete,
            GherkinFeatureReader.CreateTitleLocation(path, text, line, name),
            message));
    }

    private static string CellWord(int count) => count == 1 ? "cell" : "cells";
}
