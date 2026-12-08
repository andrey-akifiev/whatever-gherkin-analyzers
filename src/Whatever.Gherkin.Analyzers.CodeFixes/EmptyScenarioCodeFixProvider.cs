using System.Collections.Immutable;
using System.Composition;
using System.Globalization;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.Text;

namespace Whatever.Gherkin.Analyzers.CodeFixes;

/// <summary>
/// Inserts a Given step into an empty scenario reported by WEGA012.
/// </summary>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(EmptyScenarioCodeFixProvider))]
[Shared]
public sealed class EmptyScenarioCodeFixProvider : CodeFixProvider
{
    public override ImmutableArray<string> FixableDiagnosticIds { get; } =
        ImmutableArray.Create(GherkinDiagnostics.EmptyScenarioDiagnosticId);

    public override FixAllProvider GetFixAllProvider() => WellKnownFixAllProviders.BatchFixer;

    public override Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        foreach (var diagnostic in context.Diagnostics)
        {
            if (diagnostic.Id != GherkinDiagnostics.EmptyScenarioDiagnosticId
                || GherkinDocumentEditor.Find(context.Document.Project.Solution, diagnostic) is null
                || !diagnostic.Properties.TryGetValue(GherkinDiagnostics.KeywordProperty, out var keyword)
                || keyword is not { Length: > 0 }
                || !diagnostic.Properties.TryGetValue(GherkinDiagnostics.IndentProperty, out var indentText)
                || !int.TryParse(indentText, NumberStyles.None, CultureInfo.InvariantCulture, out var indent)
                || !diagnostic.Properties.TryGetValue(GherkinDiagnostics.InsertAtProperty, out var lineText)
                || !int.TryParse(lineText, NumberStyles.None, CultureInfo.InvariantCulture, out var lineIndex))
            {
                continue;
            }

            var given = keyword;
            var spaces = indent;
            var line = lineIndex;
            context.RegisterCodeFix(
                CodeAction.Create(
                    "Insert a '" + given + "' step",
                    cancellationToken => GherkinDocumentEditor.ApplyAsync(
                        context.Document.Project.Solution,
                        diagnostic,
                        text => Insert(text, line, spaces, given),
                        cancellationToken),
                    nameof(EmptyScenarioCodeFixProvider)),
                diagnostic);
        }

        return Task.CompletedTask;
    }

    private static SourceText Insert(SourceText text, int lineIndex, int indent, string keyword)
    {
        if (lineIndex < 0 || lineIndex >= text.Lines.Count)
        {
            return text;
        }

        var target = text.Lines[lineIndex];
        var step = new string(' ', Math.Max(0, indent)) + keyword + " ";
        if (target.EndIncludingLineBreak > target.End)
        {
            var newline = text.ToString(TextSpan.FromBounds(target.End, target.EndIncludingLineBreak));
            return text.WithChanges(new TextChange(new TextSpan(target.EndIncludingLineBreak, 0), step + newline));
        }

        return text.WithChanges(new TextChange(new TextSpan(target.End, 0), "\n" + step));
    }
}
