using System.Collections.Immutable;
using System.Composition;
using System.Globalization;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;

namespace Whatever.Gherkin.Analyzers.CodeFixes;

/// <summary>
/// Reindents a Gherkin line reported by WEGA005 to the expected number of spaces.
/// </summary>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(IndentationCodeFixProvider))]
[Shared]
public sealed class IndentationCodeFixProvider : CodeFixProvider
{
    public override ImmutableArray<string> FixableDiagnosticIds { get; } =
        ImmutableArray.Create(GherkinDiagnostics.IndentationDiagnosticId);

    public override FixAllProvider GetFixAllProvider() => WellKnownFixAllProviders.BatchFixer;

    public override Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        foreach (var diagnostic in context.Diagnostics)
        {
            if (diagnostic.Id != GherkinDiagnostics.IndentationDiagnosticId
                || GherkinDocumentEditor.Find(context.Document.Project.Solution, diagnostic) is null
                || !diagnostic.Properties.TryGetValue(GherkinDiagnostics.IndentProperty, out var raw)
                || !int.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out var indent))
            {
                continue;
            }

            var line = diagnostic.Location.GetLineSpan().StartLinePosition.Line;
            var spaces = indent;
            context.RegisterCodeFix(
                CodeAction.Create(
                    "Reindent to " + spaces.ToString(CultureInfo.InvariantCulture) + " spaces",
                    cancellationToken => GherkinDocumentEditor.ApplyAsync(
                        context.Document.Project.Solution,
                        diagnostic,
                        text => GherkinDocumentEditor.SetIndent(text, line, spaces),
                        cancellationToken),
                    nameof(IndentationCodeFixProvider)),
                diagnostic);
        }

        return Task.CompletedTask;
    }
}
