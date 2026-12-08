using System.Collections.Immutable;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;
using GherkinRule = global::Gherkin.Ast.Rule;
using GherkinScenario = global::Gherkin.Ast.Scenario;

namespace Whatever.Gherkin.Analyzers;

/// <summary>
/// Reports WEGA016 when a scenario-outline placeholder is not an Examples column, or a column is unused.
/// Placeholders in the scenario name count as uses of a column.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class ExamplesPlaceholderAnalyzer : DiagnosticAnalyzer
{
    private static readonly Regex Placeholder = new("<([^<>]+)>", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
        ImmutableArray.Create(GherkinDiagnostics.ExamplesPlaceholderMustMatchColumn);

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
            switch (child)
            {
                case GherkinScenario scenario:
                    Check(context, file.Path, text, feature.Language, scenario);
                    break;
                case GherkinRule rule:
                    foreach (var nested in rule.Children)
                    {
                        if (nested is GherkinScenario nestedScenario)
                        {
                            Check(context, file.Path, text, feature.Language, nestedScenario);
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
        string? language,
        GherkinScenario scenario)
    {
        if (!GherkinDialects.IsOutline(language, scenario.Keyword))
        {
            return;
        }

        var headers = new List<Header>();
        foreach (var examples in scenario.Examples ?? Array.Empty<global::Gherkin.Ast.Examples>())
        {
            if (examples.TableHeader is null)
            {
                continue;
            }

            var header = new Header();
            foreach (var cell in examples.TableHeader.Cells)
            {
                var name = cell.Value?.Trim() ?? string.Empty;
                if (name.Length == 0 || cell.Location.Line <= 0 || cell.Location.Line > text.Lines.Count)
                {
                    continue;
                }

                var line = text.Lines[cell.Location.Line - 1];
                var start = line.Start + Math.Max(0, cell.Location.Column - 1);
                var length = Math.Min(name.Length, Math.Max(0, line.End - start));
                header.Names.Add(name);
                header.Columns.Add((name, new TextSpan(start, length)));
            }

            if (header.Columns.Count > 0)
            {
                headers.Add(header);
            }
        }

        if (headers.Count == 0)
        {
            return;
        }

        var found = new List<(string Name, TextSpan Span)>();
        var used = new HashSet<string>(StringComparer.Ordinal);
        Collect(text, scenario.Location.Line, scenario.Name, found, used);
        foreach (var step in scenario.Steps ?? Array.Empty<global::Gherkin.Ast.Step>())
        {
            Collect(text, step.Location.Line, step.Text, found, used);
            if (step.DataTable is not null)
            {
                foreach (var row in step.DataTable.Rows)
                {
                    foreach (var cell in row.Cells)
                    {
                        Collect(text, cell.Location.Line, cell.Value, found, used);
                    }
                }
            }

            CollectDocString(text, step.DocString, found, used);
        }

        foreach (var placeholder in found)
        {
            if (headers.Any(header => !header.Names.Contains(placeholder.Name)))
            {
                context.ReportDiagnostic(Diagnostic.Create(
                    GherkinDiagnostics.ExamplesPlaceholderMustMatchColumn,
                    Location.Create(path, placeholder.Span, text.Lines.GetLinePositionSpan(placeholder.Span)),
                    "Placeholder '<" + placeholder.Name + ">' is not an Examples column"));
            }
        }

        foreach (var header in headers)
        {
            foreach (var column in header.Columns)
            {
                if (used.Contains(column.Name))
                {
                    continue;
                }

                context.ReportDiagnostic(Diagnostic.Create(
                    GherkinDiagnostics.ExamplesPlaceholderMustMatchColumn,
                    Location.Create(path, column.Span, text.Lines.GetLinePositionSpan(column.Span)),
                    "Examples column '" + column.Name + "' is not used"));
            }
        }
    }

    private static void Collect(
        SourceText text,
        int lineNumber,
        string? source,
        List<(string Name, TextSpan Span)> found,
        HashSet<string> used)
    {
        if (string.IsNullOrEmpty(source) || lineNumber <= 0 || lineNumber > text.Lines.Count)
        {
            return;
        }

        var line = text.Lines[lineNumber - 1];
        var lineText = text.ToString(line.Span);
        var from = 0;
        foreach (Match match in Placeholder.Matches(source))
        {
            var name = match.Groups[1].Value.Trim();
            if (name.Length == 0)
            {
                continue;
            }

            used.Add(name);
            var local = lineText.IndexOf(match.Value, from, StringComparison.Ordinal);
            if (local < 0)
            {
                continue;
            }

            from = local + match.Length;
            found.Add((name, new TextSpan(line.Start + local, match.Length)));
        }
    }

    private static void CollectDocString(
        SourceText text,
        global::Gherkin.Ast.DocString? docString,
        List<(string Name, TextSpan Span)> found,
        HashSet<string> used)
    {
        if (docString is null || docString.Location.Line <= 0)
        {
            return;
        }

        var delimiter = string.IsNullOrEmpty(docString.Delimiter) ? "\"\"\"" : docString.Delimiter;
        for (var lineNumber = docString.Location.Line + 1; lineNumber <= text.Lines.Count; lineNumber++)
        {
            var lineText = text.ToString(text.Lines[lineNumber - 1].Span);
            var trimmed = lineText.Trim();
            if (trimmed.StartsWith(delimiter, StringComparison.Ordinal)
                && trimmed.Substring(delimiter.Length).Trim().Length == 0)
            {
                break;
            }

            Collect(text, lineNumber, lineText, found, used);
        }
    }

    private sealed class Header
    {
        public HashSet<string> Names { get; } = new(StringComparer.Ordinal);

        public List<(string Name, TextSpan Span)> Columns { get; } = new();
    }
}
