using System.Collections.Immutable;
using System.Globalization;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;
using GherkinBackground = global::Gherkin.Ast.Background;
using GherkinDataTable = global::Gherkin.Ast.DataTable;
using GherkinDocString = global::Gherkin.Ast.DocString;
using GherkinExamples = global::Gherkin.Ast.Examples;
using GherkinLocation = global::Gherkin.Ast.Location;
using GherkinRule = global::Gherkin.Ast.Rule;
using GherkinScenario = global::Gherkin.Ast.Scenario;
using GherkinStep = global::Gherkin.Ast.Step;
using GherkinTableRow = global::Gherkin.Ast.TableRow;
using GherkinTag = global::Gherkin.Ast.Tag;

namespace Whatever.Gherkin.Analyzers;

/// <summary>
/// Reports WEGA005 when a Gherkin keyword is not indented by two spaces for each nesting level.
/// Feature is at column 0. Rules, backgrounds, and scenarios indent under their parent.
/// Steps and examples indent under the scenario. Tables and doc strings indent under that line.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class IndentationAnalyzer : DiagnosticAnalyzer
{
    private const int Unit = 2;

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
        ImmutableArray.Create(GherkinDiagnostics.IncorrectIndentation);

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

        Check(context, file.Path, text, Label(feature.Keyword), feature.Location, expected: 0);
        CheckTags(context, file.Path, text, feature.Tags, expected: 0);
        foreach (var child in feature.Children)
        {
            Walk(context, file.Path, text, child, parentIndent: 0);
        }
    }

    private static void Walk(
        AdditionalFileAnalysisContext context,
        string path,
        SourceText text,
        global::Gherkin.Ast.IHasLocation child,
        int parentIndent)
    {
        var indent = parentIndent + Unit;
        switch (child)
        {
            case GherkinBackground background:
                Check(context, path, text, Label(background.Keyword), background.Location, indent);
                CheckSteps(context, path, text, background.Steps, indent);
                break;
            case GherkinScenario scenario:
                Check(context, path, text, Label(scenario.Keyword), scenario.Location, indent);
                CheckTags(context, path, text, scenario.Tags, indent);
                CheckSteps(context, path, text, scenario.Steps, indent);
                foreach (var examples in scenario.Examples)
                {
                    CheckExamples(context, path, text, examples, indent);
                }

                break;
            case GherkinRule rule:
                Check(context, path, text, Label(rule.Keyword), rule.Location, indent);
                CheckTags(context, path, text, rule.Tags, indent);
                foreach (var nested in rule.Children)
                {
                    Walk(context, path, text, nested, indent);
                }

                break;
        }
    }

    private static void CheckSteps(
        AdditionalFileAnalysisContext context,
        string path,
        SourceText text,
        IEnumerable<GherkinStep> steps,
        int parentIndent)
    {
        var stepIndent = parentIndent + Unit;
        foreach (var step in steps)
        {
            Check(context, path, text, Label(step.Keyword), step.Location, stepIndent);
            if (step.DataTable is { } table)
            {
                foreach (var row in table.Rows)
                {
                    CheckRow(context, path, text, row, stepIndent + Unit);
                }
            }

            if (step.DocString is { } docString)
            {
                Check(context, path, text, "Doc string", docString.Location, stepIndent + Unit);
                CheckClosingDelimiter(context, path, text, docString, stepIndent + Unit);
            }
        }
    }

    private static void CheckExamples(
        AdditionalFileAnalysisContext context,
        string path,
        SourceText text,
        GherkinExamples examples,
        int scenarioIndent)
    {
        var examplesIndent = scenarioIndent + Unit;
        Check(context, path, text, Label(examples.Keyword), examples.Location, examplesIndent);
        CheckTags(context, path, text, examples.Tags, examplesIndent);
        var rowIndent = examplesIndent + Unit;
        if (examples.TableHeader is { } header)
        {
            CheckRow(context, path, text, header, rowIndent);
        }

        foreach (var row in examples.TableBody)
        {
            CheckRow(context, path, text, row, rowIndent);
        }
    }

    private static void CheckRow(
        AdditionalFileAnalysisContext context,
        string path,
        SourceText text,
        GherkinTableRow row,
        int expected) =>
        Check(context, path, text, "Table row", row.Location, expected);

    private static void CheckTags(
        AdditionalFileAnalysisContext context,
        string path,
        SourceText text,
        IEnumerable<GherkinTag> tags,
        int expected)
    {
        foreach (var tag in tags)
        {
            if (tag.Location.Line <= 0 || !StartsLine(text, tag.Location))
            {
                continue;
            }

            Check(context, path, text, "Tag", tag.Location, expected);
        }
    }

    private static void CheckClosingDelimiter(
        AdditionalFileAnalysisContext context,
        string path,
        SourceText text,
        GherkinDocString docString,
        int expected)
    {
        var delimiter = string.IsNullOrEmpty(docString.Delimiter) ? "\"\"\"" : docString.Delimiter;
        for (var lineNumber = docString.Location.Line + 1; lineNumber <= text.Lines.Count; lineNumber++)
        {
            var line = text.Lines[lineNumber - 1];
            var lineText = text.ToString(line.Span);
            var leading = LeadingLength(lineText);
            if (lineText.Substring(leading).Trim() != delimiter)
            {
                continue;
            }

            if (leading != expected)
            {
                Report(context, path, text, "Doc string", lineNumber, leading, expected);
            }

            return;
        }
    }

    private static void Check(
        AdditionalFileAnalysisContext context,
        string path,
        SourceText text,
        string label,
        GherkinLocation location,
        int expected)
    {
        if (location.Line <= 0)
        {
            return;
        }

        var actual = location.Column <= 0 ? 0 : location.Column - 1;
        if (actual == expected)
        {
            return;
        }

        Report(context, path, text, label, location.Line, actual, expected);
    }

    private static void Report(
        AdditionalFileAnalysisContext context,
        string path,
        SourceText text,
        string label,
        int lineNumber,
        int actual,
        int expected)
    {
        if (lineNumber <= 0 || text.Lines.Count == 0)
        {
            return;
        }

        var line = text.Lines[Clamp(lineNumber - 1, 0, text.Lines.Count - 1)];
        var lineText = text.ToString(line.Span);
        var leading = LeadingLength(lineText);
        TextSpan span;
        if (leading > 0)
        {
            span = new TextSpan(line.Start, leading);
        }
        else if (lineText.Length == 0)
        {
            span = new TextSpan(line.Start, 0);
        }
        else
        {
            var token = 0;
            while (token < lineText.Length && lineText[token] != ' ' && lineText[token] != '\t')
            {
                token++;
            }

            span = new TextSpan(line.Start, token == 0 ? 1 : token);
        }

        context.ReportDiagnostic(Diagnostic.Create(
            GherkinDiagnostics.IncorrectIndentation,
            Location.Create(path, span, text.Lines.GetLinePositionSpan(span)),
            ImmutableDictionary<string, string?>.Empty.Add(
                GherkinDiagnostics.IndentProperty,
                expected.ToString(CultureInfo.InvariantCulture)),
            label,
            actual,
            expected));
    }

    private static bool StartsLine(SourceText text, GherkinLocation location)
    {
        if (location.Line <= 0 || location.Line > text.Lines.Count)
        {
            return false;
        }

        var lineText = text.ToString(text.Lines[location.Line - 1].Span);
        var column = location.Column <= 0 ? 1 : location.Column;
        return LeadingLength(lineText) == column - 1;
    }

    private static int LeadingLength(string lineText)
    {
        var index = 0;
        while (index < lineText.Length && lineText[index] is ' ' or '\t')
        {
            index++;
        }

        return index;
    }

    private static string Label(string? keyword)
    {
        var trimmed = keyword?.Trim();
        return string.IsNullOrEmpty(trimmed) ? "Line" : trimmed!;
    }

    private static int Clamp(int value, int min, int max)
    {
        if (value < min)
        {
            return min;
        }

        return value > max ? max : value;
    }
}
