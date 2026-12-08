using System.Collections.Immutable;
using System.Composition;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;

namespace Whatever.Gherkin.Analyzers.CodeFixes;

/// <summary>
/// Replaces a When keyword reported by WEGA009 with And, so the step continues the Then step.
/// </summary>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(WhenAfterThenCodeFixProvider))]
[Shared]
public sealed class WhenAfterThenCodeFixProvider : CodeFixProvider
{
    public override ImmutableArray<string> FixableDiagnosticIds { get; } =
        ImmutableArray.Create(GherkinDiagnostics.WhenAfterThenDiagnosticId);

    public override FixAllProvider GetFixAllProvider() => WellKnownFixAllProviders.BatchFixer;

    public override Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        foreach (var diagnostic in context.Diagnostics)
        {
            if (diagnostic.Id != GherkinDiagnostics.WhenAfterThenDiagnosticId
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
                    "Replace When with '" + replacement + "'",
                    cancellationToken => GherkinDocumentEditor.ApplyAsync(
                        context.Document.Project.Solution,
                        diagnostic,
                        text => GherkinDocumentEditor.ReplaceSpans(text, new[] { span }, new[] { replacement }),
                        cancellationToken),
                    nameof(WhenAfterThenCodeFixProvider)),
                diagnostic);
        }

        return Task.CompletedTask;
    }
}
