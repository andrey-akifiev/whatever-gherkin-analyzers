using System.Collections.Immutable;
using System.Composition;
using System.Globalization;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.Text;

namespace Whatever.Gherkin.Analyzers.CodeFixes;

/// <summary>
/// Sorts one tag list reported by WEGA006. Surrounding whitespace and other lines stay in place.
/// </summary>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(TagOrderCodeFixProvider))]
[Shared]
public sealed class TagOrderCodeFixProvider : CodeFixProvider
{
    public override ImmutableArray<string> FixableDiagnosticIds { get; } =
        ImmutableArray.Create(GherkinDiagnostics.TagOrderDiagnosticId);

    public override FixAllProvider GetFixAllProvider() => WellKnownFixAllProviders.BatchFixer;

    public override Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        foreach (var diagnostic in context.Diagnostics)
        {
            if (diagnostic.Id != GherkinDiagnostics.TagOrderDiagnosticId
                || GherkinDocumentEditor.Find(context.Document.Project.Solution, diagnostic) is null
                || !TryReadFix(diagnostic, out var spans, out var sorted))
            {
                continue;
            }

            var tagSpans = spans;
            var sortedTags = sorted;
            context.RegisterCodeFix(
                CodeAction.Create(
                    "Sort tags alphabetically",
                    cancellationToken => GherkinDocumentEditor.ApplyAsync(
                        context.Document.Project.Solution,
                        diagnostic,
                        text => GherkinDocumentEditor.ReplaceSpans(text, tagSpans, sortedTags),
                        cancellationToken),
                    nameof(TagOrderCodeFixProvider)),
                diagnostic);
        }

        return Task.CompletedTask;
    }

    private static bool TryReadFix(Diagnostic diagnostic, out IReadOnlyList<TextSpan> spans, out IReadOnlyList<string> sorted)
    {
        spans = Array.Empty<TextSpan>();
        sorted = Array.Empty<string>();
        if (!diagnostic.Properties.TryGetValue(GherkinDiagnostics.SortedTagsProperty, out var sortedText)
            || sortedText is not { Length: > 0 }
            || !diagnostic.Properties.TryGetValue(GherkinDiagnostics.TagSpansProperty, out var spanText)
            || spanText is not { Length: > 0 })
        {
            return false;
        }

        var names = sortedText.Split('\n');
        var parts = spanText.Split(',');
        if (names.Length != parts.Length || names.Length < 2)
        {
            return false;
        }

        var parsed = new TextSpan[parts.Length];
        for (var index = 0; index < parts.Length; index++)
        {
            var bits = parts[index].Split(':');
            if (bits.Length != 2
                || !int.TryParse(bits[0], NumberStyles.None, CultureInfo.InvariantCulture, out var start)
                || !int.TryParse(bits[1], NumberStyles.None, CultureInfo.InvariantCulture, out var length))
            {
                return false;
            }

            parsed[index] = new TextSpan(start, length);
        }

        spans = parsed;
        sorted = names;
        return true;
    }
}
