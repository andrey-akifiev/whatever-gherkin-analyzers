using System.Collections.Immutable;
using System.Composition;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.Text;

namespace Whatever.Gherkin.Analyzers.CodeFixes;

/// <summary>
/// Rewrites a single-quoted string parameter reported by WEGA011 with double quotes.
/// </summary>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(StepParameterQuoteCodeFixProvider))]
[Shared]
public sealed class StepParameterQuoteCodeFixProvider : CodeFixProvider
{
    public override ImmutableArray<string> FixableDiagnosticIds { get; } =
        ImmutableArray.Create(GherkinDiagnostics.StepParameterQuoteDiagnosticId);

    public override FixAllProvider GetFixAllProvider() => WellKnownFixAllProviders.BatchFixer;

    public override Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        foreach (var diagnostic in context.Diagnostics)
        {
            if (diagnostic.Id != GherkinDiagnostics.StepParameterQuoteDiagnosticId
                || GherkinDocumentEditor.Find(context.Document.Project.Solution, diagnostic) is null)
            {
                continue;
            }

            var span = diagnostic.Location.SourceSpan;
            context.RegisterCodeFix(
                CodeAction.Create(
                    "Use double quotes for the string parameter",
                    cancellationToken => GherkinDocumentEditor.ApplyAsync(
                        context.Document.Project.Solution,
                        diagnostic,
                        text => Replace(text, span),
                        cancellationToken),
                    nameof(StepParameterQuoteCodeFixProvider)),
                diagnostic);
        }

        return Task.CompletedTask;
    }

    private static SourceText Replace(SourceText text, TextSpan span)
    {
        if (span.Start < 0 || span.End > text.Length || span.Length < 2)
        {
            return text;
        }

        var quoted = text.ToString(span);
        return GherkinDocumentEditor.ReplaceSpans(text, new[] { span }, new[] { ToDoubleQuotes(quoted) });
    }

    internal static string ToDoubleQuotes(string quoted)
    {
        if (quoted.Length < 2 || quoted[0] != '\'' || quoted[quoted.Length - 1] != '\'')
        {
            return quoted;
        }

        var inner = quoted.Substring(1, quoted.Length - 2);
        var decoded = new StringBuilder(inner.Length);
        for (var index = 0; index < inner.Length; index++)
        {
            if (inner[index] == '\\' && index + 1 < inner.Length && inner[index + 1] is '\'' or '\\')
            {
                decoded.Append(inner[index + 1]);
                index++;
                continue;
            }

            decoded.Append(inner[index]);
        }

        var encoded = new StringBuilder(decoded.Length + 2);
        encoded.Append('"');
        for (var index = 0; index < decoded.Length; index++)
        {
            var current = decoded[index];
            if (current is '"' or '\\')
            {
                encoded.Append('\\');
            }

            encoded.Append(current);
        }

        encoded.Append('"');
        return encoded.ToString();
    }
}
