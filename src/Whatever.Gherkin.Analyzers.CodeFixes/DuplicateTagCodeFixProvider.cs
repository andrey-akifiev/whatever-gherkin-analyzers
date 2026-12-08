using System.Collections.Immutable;
using System.Composition;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.Text;

namespace Whatever.Gherkin.Analyzers.CodeFixes;

/// <summary>
/// Removes a repeated tag reported by WEGA017.
/// </summary>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(DuplicateTagCodeFixProvider))]
[Shared]
public sealed class DuplicateTagCodeFixProvider : CodeFixProvider
{
    public override ImmutableArray<string> FixableDiagnosticIds { get; } =
        ImmutableArray.Create(GherkinDiagnostics.DuplicateTagDiagnosticId);

    public override FixAllProvider GetFixAllProvider() => WellKnownFixAllProviders.BatchFixer;

    public override Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        foreach (var diagnostic in context.Diagnostics)
        {
            if (diagnostic.Id != GherkinDiagnostics.DuplicateTagDiagnosticId
                || GherkinDocumentEditor.Find(context.Document.Project.Solution, diagnostic) is null)
            {
                continue;
            }

            var span = diagnostic.Location.SourceSpan;
            context.RegisterCodeFix(
                CodeAction.Create(
                    "Remove the duplicate tag",
                    cancellationToken => GherkinDocumentEditor.ApplyAsync(
                        context.Document.Project.Solution,
                        diagnostic,
                        text => Remove(text, span),
                        cancellationToken),
                    nameof(DuplicateTagCodeFixProvider)),
                diagnostic);
        }

        return Task.CompletedTask;
    }

    private static SourceText Remove(SourceText text, TextSpan span)
    {
        if (span.Start < 0 || span.End > text.Length)
        {
            return text;
        }

        var line = text.Lines.GetLineFromPosition(span.Start);
        var lineText = text.ToString(line.Span);
        var before = lineText.Substring(0, Math.Max(0, span.Start - line.Start)).Trim();
        var after = span.End <= line.End
            ? lineText.Substring(span.End - line.Start).Trim()
            : string.Empty;
        if (before.Length == 0 && after.Length == 0)
        {
            var end = line.EndIncludingLineBreak;
            return text.WithChanges(new TextChange(TextSpan.FromBounds(line.Start, end), string.Empty));
        }

        var removeStart = span.Start;
        if (removeStart > line.Start && text[removeStart - 1] is ' ' or '\t')
        {
            removeStart--;
        }

        return text.WithChanges(new TextChange(TextSpan.FromBounds(removeStart, span.End), string.Empty));
    }
}
