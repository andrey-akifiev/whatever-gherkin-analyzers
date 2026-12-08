using System.Collections.Immutable;
using System.Composition;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.Text;

namespace Whatever.Gherkin.Analyzers.CodeFixes;

/// <summary>
/// Replaces the keyword reported by WEGA013 or WEGA018 with the dialect's Given keyword.
/// </summary>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(GivenKeywordCodeFixProvider))]
[Shared]
public sealed class GivenKeywordCodeFixProvider : CodeFixProvider
{
    public override ImmutableArray<string> FixableDiagnosticIds { get; } =
        ImmutableArray.Create(
            GherkinDiagnostics.FirstStepKeywordDiagnosticId,
            GherkinDiagnostics.BackgroundStepDiagnosticId);

    public override FixAllProvider GetFixAllProvider() => WellKnownFixAllProviders.BatchFixer;

    public override Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        foreach (var diagnostic in context.Diagnostics)
        {
            if ((diagnostic.Id != GherkinDiagnostics.FirstStepKeywordDiagnosticId
                    && diagnostic.Id != GherkinDiagnostics.BackgroundStepDiagnosticId)
                || GherkinDocumentEditor.Find(context.Document.Project.Solution, diagnostic) is null
                || !diagnostic.Properties.TryGetValue(GherkinDiagnostics.KeywordProperty, out var keyword)
                || keyword is not { Length: > 0 })
            {
                continue;
            }

            var title = diagnostic.Id == GherkinDiagnostics.BackgroundStepDiagnosticId
                ? "Replace the Background step with '" + keyword + "'"
                : "Replace the first step with '" + keyword + "'";
            var span = diagnostic.Location.SourceSpan;
            var replacement = keyword;
            context.RegisterCodeFix(
                CodeAction.Create(
                    title,
                    cancellationToken => GherkinDocumentEditor.ApplyAsync(
                        context.Document.Project.Solution,
                        diagnostic,
                        text => Replace(text, span, replacement),
                        cancellationToken),
                    diagnostic.Id),
                diagnostic);
        }

        return Task.CompletedTask;
    }

    private static SourceText Replace(SourceText text, TextSpan span, string replacement)
    {
        if (span.Start < 0 || span.End > text.Length)
        {
            return text;
        }

        return GherkinDocumentEditor.ReplaceSpans(text, new[] { span }, new[] { replacement });
    }
}
