using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Whatever.Gherkin.Analyzers;

/// <summary>
/// Reports WEGA019 when a step data table is jagged or contains an empty cell.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class DataTableShapeAnalyzer : DiagnosticAnalyzer
{
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
        ImmutableArray.Create(GherkinDiagnostics.DataTableMustBeRectangular);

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
        foreach (var table in GherkinTables.Scan(text, language))
        {
            if (table.Examples || table.Rows.Count == 0)
            {
                continue;
            }

            var expected = table.Rows[0].Cells.Count;
            for (var index = 0; index < table.Rows.Count; index++)
            {
                var row = table.Rows[index];
                if (index > 0 && row.Cells.Count != expected)
                {
                    context.ReportDiagnostic(Diagnostic.Create(
                        GherkinDiagnostics.DataTableMustBeRectangular,
                        Location.Create(file.Path, row.Span, row.LineSpan),
                        "Data table row has " + row.Cells.Count + " " + (row.Cells.Count == 1 ? "cell" : "cells") + "; expected " + expected));
                }

                foreach (var cell in row.Cells)
                {
                    if (cell.Value.Length > 0)
                    {
                        continue;
                    }

                    context.ReportDiagnostic(Diagnostic.Create(
                        GherkinDiagnostics.DataTableMustBeRectangular,
                        Location.Create(file.Path, cell.Span, cell.LineSpan),
                        "Data table cell must not be empty"));
                }
            }
        }
    }
}
