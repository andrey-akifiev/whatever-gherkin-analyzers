using System.Collections.Immutable;
using System.Composition;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;

namespace Whatever.Gherkin.Analyzers.CodeFixes;

/// <summary>
/// Rewrites a Gherkin keyword reported by WEGA007 with the capitalization from the feature language.
/// </summary>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(KeywordCapitalizationCodeFixProvider))]
[Shared]
public sealed class KeywordCapitalizationCodeFixProvider : CodeFixProvider
{
    public override ImmutableArray<string> FixableDiagnosticIds { get; } =
        ImmutableArray.Create(GherkinDiagnostics.KeywordCapitalizationDiagnosticId);

    public override FixAllProvider GetFixAllProvider() => WellKnownFixAllProviders.BatchFixer;

    public override Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        foreach (var diagnostic in context.Diagnostics)
        {
            if (diagnostic.Id != GherkinDiagnostics.KeywordCapitalizationDiagnosticId
                || GherkinDocumentEditor.Find(context.Document.Project.Solution, diagnostic) is null
                || !diagnostic.Properties.TryGetValue(GherkinDiagnostics.KeywordProperty, out var keyword)
                || keyword is not { Length: > 0 })
            {
                continue;
            }

            var canonical = keyword;
            var span = diagnostic.Location.SourceSpan;
            context.RegisterCodeFix(
                CodeAction.Create(
                    "Capitalize keyword to '" + canonical + "'",
                    cancellationToken => GherkinDocumentEditor.ApplyAsync(
                        context.Document.Project.Solution,
                        diagnostic,
                        text => GherkinDocumentEditor.ReplaceSpans(text, new[] { span }, new[] { canonical }),
                        cancellationToken),
                    nameof(KeywordCapitalizationCodeFixProvider)),
                diagnostic);
        }

        return Task.CompletedTask;
    }
}
