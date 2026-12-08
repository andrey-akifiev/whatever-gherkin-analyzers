using System.Collections.Immutable;
using System.Composition;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;

namespace Whatever.Gherkin.Analyzers.CodeFixes;

/// <summary>
/// Capitalizes the first letter of a step text reported by WEGA008.
/// </summary>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(StepTextCapitalizationCodeFixProvider))]
[Shared]
public sealed class StepTextCapitalizationCodeFixProvider : CodeFixProvider
{
    public override ImmutableArray<string> FixableDiagnosticIds { get; } =
        ImmutableArray.Create(GherkinDiagnostics.StepTextCapitalizationDiagnosticId);

    public override FixAllProvider GetFixAllProvider() => WellKnownFixAllProviders.BatchFixer;

    public override Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        foreach (var diagnostic in context.Diagnostics)
        {
            if (diagnostic.Id != GherkinDiagnostics.StepTextCapitalizationDiagnosticId
                || GherkinDocumentEditor.Find(context.Document.Project.Solution, diagnostic) is null)
            {
                continue;
            }

            var span = diagnostic.Location.SourceSpan;
            context.RegisterCodeFix(
                CodeAction.Create(
                    "Capitalize the step text",
                    cancellationToken => GherkinDocumentEditor.ApplyAsync(
                        context.Document.Project.Solution,
                        diagnostic,
                        text => Capitalize(text, span),
                        cancellationToken),
                    nameof(StepTextCapitalizationCodeFixProvider)),
                diagnostic);
        }

        return Task.CompletedTask;
    }

    private static Microsoft.CodeAnalysis.Text.SourceText Capitalize(Microsoft.CodeAnalysis.Text.SourceText text, Microsoft.CodeAnalysis.Text.TextSpan span)
    {
        if (span.Start < 0 || span.End > text.Length || span.Length == 0)
        {
            return text;
        }

        var letter = text.ToString(span);
        return GherkinDocumentEditor.ReplaceSpans(text, new[] { span }, new[] { letter.ToUpperInvariant() });
    }
}
