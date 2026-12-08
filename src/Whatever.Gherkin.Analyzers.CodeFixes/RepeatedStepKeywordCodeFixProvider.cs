using System.Collections.Immutable;
using System.Composition;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;

namespace Whatever.Gherkin.Analyzers.CodeFixes;

/// <summary>
/// Rewrites a repeated Given, When, or Then keyword reported by WEGA010 as And.
/// </summary>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(RepeatedStepKeywordCodeFixProvider))]
[Shared]
public sealed class RepeatedStepKeywordCodeFixProvider : CodeFixProvider
{
    public override ImmutableArray<string> FixableDiagnosticIds { get; } =
        ImmutableArray.Create(GherkinDiagnostics.RepeatedStepKeywordDiagnosticId);

    public override FixAllProvider GetFixAllProvider() => WellKnownFixAllProviders.BatchFixer;

    public override Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        foreach (var diagnostic in context.Diagnostics)
        {
            if (diagnostic.Id != GherkinDiagnostics.RepeatedStepKeywordDiagnosticId
                || GherkinDocumentEditor.Find(context.Document.Project.Solution, diagnostic) is null
                || !diagnostic.Properties.TryGetValue(GherkinDiagnostics.KeywordProperty, out var keyword)
                || keyword is not { Length: > 0 })
            {
                continue;
            }

            var replacement = keyword;
            var span = diagnostic.Location.SourceSpan;
            context.RegisterCodeFix(
                CodeAction.Create(
                    "Replace the repeated keyword with '" + replacement + "'",
                    cancellationToken => GherkinDocumentEditor.ApplyAsync(
                        context.Document.Project.Solution,
                        diagnostic,
                        text => GherkinDocumentEditor.ReplaceSpans(text, new[] { span }, new[] { replacement }),
                        cancellationToken),
                    nameof(RepeatedStepKeywordCodeFixProvider)),
                diagnostic);
        }

        return Task.CompletedTask;
    }
}
