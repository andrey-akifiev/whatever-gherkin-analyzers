using System.Collections.Immutable;
using System.Globalization;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;
using GherkinRule = global::Gherkin.Ast.Rule;
using GherkinScenario = global::Gherkin.Ast.Scenario;
using GherkinTag = global::Gherkin.Ast.Tag;

namespace Whatever.Gherkin.Analyzers;

/// <summary>
/// Reports WEGA006 when the tags on a Feature, Rule, Scenario, or Examples block are not in alphabetical order.
/// Comparison is case-insensitive. Each block is ordered on its own.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class TagOrderAnalyzer : DiagnosticAnalyzer
{
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
        ImmutableArray.Create(GherkinDiagnostics.TagsMustBeAlphabetical);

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

        CheckGroup(context, file.Path, text, feature.Tags);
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
            case GherkinScenario scenario:
                CheckGroup(context, path, text, scenario.Tags);
                foreach (var examples in scenario.Examples)
                {
                    CheckGroup(context, path, text, examples.Tags);
                }

                break;
            case GherkinRule rule:
                CheckGroup(context, path, text, rule.Tags);
                foreach (var nested in rule.Children)
                {
                    Walk(context, path, text, nested);
                }

                break;
        }
    }

    private static void CheckGroup(
        AdditionalFileAnalysisContext context,
        string path,
        SourceText text,
        IEnumerable<GherkinTag>? tags)
    {
        if (tags is null)
        {
            return;
        }

        var items = new List<TagToken>();
        foreach (var tag in tags)
        {
            if (!TryReadToken(text, tag, items.Count, out var token))
            {
                return;
            }

            items.Add(token);
        }

        if (items.Count < 2 || IsSorted(items))
        {
            return;
        }

        var sorted = items
            .OrderBy(item => item.Text, StringComparer.OrdinalIgnoreCase)
            .ThenBy(item => item.Index)
            .Select(item => item.Text)
            .ToArray();
        var span = TextSpan.FromBounds(items[0].Span.Start, items[items.Count - 1].Span.End);
        var listed = string.Join(", ", items.Select(item => "'" + item.Text + "'"));
        var properties = ImmutableDictionary<string, string?>.Empty
            .Add(GherkinDiagnostics.SortedTagsProperty, string.Join("\n", sorted))
            .Add(
                GherkinDiagnostics.TagSpansProperty,
                string.Join(
                    ",",
                    items.Select(item =>
                        item.Span.Start.ToString(CultureInfo.InvariantCulture)
                        + ":"
                        + item.Span.Length.ToString(CultureInfo.InvariantCulture))));
        context.ReportDiagnostic(Diagnostic.Create(
            GherkinDiagnostics.TagsMustBeAlphabetical,
            Location.Create(path, span, text.Lines.GetLinePositionSpan(span)),
            properties,
            listed));
    }

    private static bool TryReadToken(SourceText text, GherkinTag tag, int index, out TagToken token)
    {
        token = default!;
        if (!GherkinLocations.TryTagSpan(text, tag, out var span, out var textToken))
        {
            return false;
        }

        token = new TagToken(span, textToken, index);
        return true;
    }

    private static bool IsSorted(IReadOnlyList<TagToken> items)
    {
        for (var index = 1; index < items.Count; index++)
        {
            if (string.Compare(items[index - 1].Text, items[index].Text, StringComparison.OrdinalIgnoreCase) > 0)
            {
                return false;
            }
        }

        return true;
    }

    private sealed class TagToken
    {
        public TagToken(TextSpan span, string text, int index)
        {
            Span = span;
            Text = text;
            Index = index;
        }

        public TextSpan Span { get; }

        public string Text { get; }

        public int Index { get; }
    }
}
