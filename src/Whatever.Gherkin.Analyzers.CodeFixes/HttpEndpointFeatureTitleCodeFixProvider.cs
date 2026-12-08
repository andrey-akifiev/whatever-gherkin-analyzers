using System.Collections.Immutable;
using System.Composition;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;

namespace Whatever.Gherkin.Analyzers.CodeFixes;

/// <summary>
/// Rewrites a Feature title reported by WEGA004 so it uses an allowed service name.
/// </summary>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(HttpEndpointFeatureTitleCodeFixProvider))]
[Shared]
public sealed class HttpEndpointFeatureTitleCodeFixProvider : CodeFixProvider
{
    public override ImmutableArray<string> FixableDiagnosticIds { get; } =
        ImmutableArray.Create(GherkinDiagnostics.HttpEndpointDiagnosticId);

    public override FixAllProvider GetFixAllProvider() => WellKnownFixAllProviders.BatchFixer;

    public override async Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        foreach (var diagnostic in context.Diagnostics)
        {
            if (diagnostic.Id != GherkinDiagnostics.HttpEndpointDiagnosticId
                || GherkinDocumentEditor.Find(context.Document.Project.Solution, diagnostic) is not { } document
                || !diagnostic.Properties.TryGetValue(GherkinDiagnostics.ServiceNameProperty, out var serviceName)
                || serviceName is not { Length: > 0 })
            {
                continue;
            }

            var text = await document.GetTextAsync(context.CancellationToken).ConfigureAwait(false);
            var replacement = HttpEndpointTitle.ApplyServiceName(
                GherkinDocumentEditor.TitleAt(text, diagnostic.Location.SourceSpan),
                serviceName);
            var name = serviceName;
            context.RegisterCodeFix(
                CodeAction.Create(
                    "Set the feature title to '" + replacement + "'",
                    cancellationToken => GherkinDocumentEditor.ApplyAsync(
                        context.Document.Project.Solution,
                        diagnostic,
                        source => GherkinDocumentEditor.ReplaceTitle(
                            source,
                            diagnostic.Location.SourceSpan,
                            HttpEndpointTitle.ApplyServiceName(GherkinDocumentEditor.TitleAt(source, diagnostic.Location.SourceSpan), name)),
                        cancellationToken),
                    nameof(HttpEndpointFeatureTitleCodeFixProvider)),
                diagnostic);
        }
    }
}
