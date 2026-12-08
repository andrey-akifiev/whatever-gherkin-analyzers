using System.Collections.Immutable;
using System.Composition;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;

namespace Whatever.Gherkin.Analyzers.CodeFixes;

/// <summary>
/// Inserts the project prefix from roslynsettings.json into a Feature or Scenario title reported by WEGA001.
/// </summary>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(ProjectPrefixCodeFixProvider))]
[Shared]
public sealed class ProjectPrefixCodeFixProvider : CodeFixProvider
{
    public override ImmutableArray<string> FixableDiagnosticIds { get; } =
        ImmutableArray.Create(GherkinDiagnostics.PrefixDiagnosticId);

    public override FixAllProvider GetFixAllProvider() => WellKnownFixAllProviders.BatchFixer;

    public override Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        foreach (var diagnostic in context.Diagnostics)
        {
            if (diagnostic.Id != GherkinDiagnostics.PrefixDiagnosticId
                || GherkinDocumentEditor.Find(context.Document.Project.Solution, diagnostic) is null
                || !diagnostic.Properties.TryGetValue(GherkinDiagnostics.PrefixProperty, out var prefix)
                || prefix is not { Length: > 0 })
            {
                continue;
            }

            var token = prefix;
            context.RegisterCodeFix(
                CodeAction.Create(
                    "Add " + token + " prefix to the title",
                    cancellationToken => GherkinDocumentEditor.ApplyAsync(
                        context.Document.Project.Solution,
                        diagnostic,
                        text => GherkinDocumentEditor.AddPrefix(text, diagnostic.Location.SourceSpan, token),
                        cancellationToken),
                    nameof(ProjectPrefixCodeFixProvider)),
                diagnostic);
        }

        return Task.CompletedTask;
    }
}
