using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

namespace Whatever.Gherkin.Analyzers.CodeFixes;

/// <summary>
/// Edits the feature additional file that owns a diagnostic.
/// <see cref="ApplyAsync"/> is the entry point for a code fix. There is no <c>AdditionalDocument.WithText</c> in Microsoft.CodeAnalysis 4.14; use <c>Solution.WithAdditionalDocumentText</c>.
/// </summary>
internal static class GherkinDocumentEditor
{
    public static async Task<Solution> ApplyAsync(
        Solution solution,
        Diagnostic diagnostic,
        Func<SourceText, SourceText> change,
        CancellationToken cancellationToken)
    {
        if (Find(solution, diagnostic) is not TextDocument document)
        {
            return solution;
        }

        var text = await document.GetTextAsync(cancellationToken).ConfigureAwait(false);
        var updated = change(text);
        return document switch
        {
            AdditionalDocument additional => solution.WithAdditionalDocumentText(additional.Id, updated),
            Document source => solution.WithDocumentText(source.Id, updated),
            _ => solution,
        };
    }

    public static string TitleAt(SourceText text, TextSpan span)
    {
        if (span.Start < 0 || span.End > text.Length)
        {
            return string.Empty;
        }

        var line = text.Lines.GetLineFromPosition(span.Start);
        if (span.Start == line.Start && span.End == line.End)
        {
            var lineText = text.ToString(line.Span);
            var colon = lineText.IndexOf(':');
            return colon < 0 ? lineText.Trim() : lineText.Substring(colon + 1).Trim();
        }

        return text.ToString(span);
    }

    public static SourceText AddPrefix(SourceText text, TextSpan span, string token)
    {
        if (span.Start < 0 || span.End > text.Length)
        {
            return text;
        }

        var line = text.Lines.GetLineFromPosition(span.Start);
        if (span.Start == line.Start && span.End == line.End)
        {
            return PrefixLine(text, line, token);
        }

        var title = text.ToString(span);
        var replacement = title.Length == 0 ? token : token + " " + title;
        return text.WithChanges(new TextChange(span, replacement));
    }

    public static SourceText ReplaceTitle(SourceText text, TextSpan span, string newTitle)
    {
        if (span.Start < 0 || span.End > text.Length)
        {
            return text;
        }

        var line = text.Lines.GetLineFromPosition(span.Start);
        if (span.Start == line.Start && span.End == line.End)
        {
            var lineText = text.ToString(line.Span);
            var colon = lineText.IndexOf(':');
            if (colon < 0)
            {
                return text.WithChanges(new TextChange(line.Span, lineText + " " + newTitle));
            }

            var titleStart = colon + 1;
            while (titleStart < lineText.Length && lineText[titleStart] == ' ')
            {
                titleStart++;
            }

            var prefix = titleStart == colon + 1 ? " " : string.Empty;
            var replaceSpan = new TextSpan(line.Start + titleStart, lineText.Length - titleStart);
            return text.WithChanges(new TextChange(replaceSpan, prefix + newTitle));
        }

        return text.WithChanges(new TextChange(span, newTitle));
    }

    public static SourceText SetIndent(SourceText text, int lineIndex, int spaces)
    {
        if (lineIndex < 0 || lineIndex >= text.Lines.Count)
        {
            return text;
        }

        var line = text.Lines[lineIndex];
        var lineText = text.ToString(line.Span);
        var contentStart = 0;
        while (contentStart < lineText.Length && lineText[contentStart] is ' ' or '\t')
        {
            contentStart++;
        }

        var replacement = new string(' ', spaces < 0 ? 0 : spaces) + lineText.Substring(contentStart);
        if (replacement == lineText)
        {
            return text;
        }

        return text.WithChanges(new TextChange(line.Span, replacement));
    }

    public static SourceText ReplaceSpans(SourceText text, IReadOnlyList<TextSpan> spans, IReadOnlyList<string> replacements)
    {
        if (spans.Count != replacements.Count)
        {
            return text;
        }

        var changes = new List<TextChange>(spans.Count);
        for (var index = 0; index < spans.Count; index++)
        {
            var span = spans[index];
            if (span.Start < 0 || span.End > text.Length)
            {
                return text;
            }

            changes.Add(new TextChange(span, replacements[index]));
        }

        changes.Sort((left, right) => left.Span.Start.CompareTo(right.Span.Start));
        return text.WithChanges(changes);
    }

    public static TextDocument? Find(Solution solution, Diagnostic diagnostic)
    {
        var path = diagnostic.Location.SourceTree?.FilePath;
        if (string.IsNullOrEmpty(path))
        {
            path = diagnostic.Location.GetLineSpan().Path;
        }

        if (path is not { Length: > 0 } featurePath)
        {
            return null;
        }

        foreach (var project in solution.Projects)
        {
            foreach (var additional in project.AdditionalDocuments)
            {
                if (SamePath(additional.FilePath, featurePath))
                {
                    return additional;
                }
            }

            foreach (var document in project.Documents)
            {
                if (SamePath(document.FilePath, featurePath))
                {
                    return document;
                }
            }
        }

        return null;
    }

    private static SourceText PrefixLine(SourceText text, TextLine line, string token)
    {
        var lineText = text.ToString(line.Span);
        var colon = lineText.IndexOf(':');
        if (colon < 0)
        {
            return text.WithChanges(new TextChange(new TextSpan(line.Start, 0), token + " "));
        }

        var insert = colon + 1;
        while (insert < lineText.Length && lineText[insert] == ' ')
        {
            insert++;
        }

        var needsSpaceAfterColon = insert == colon + 1;
        var restIsEmpty = insert >= lineText.Length;
        var insertion = (needsSpaceAfterColon ? " " : string.Empty)
            + token
            + (restIsEmpty ? string.Empty : " ");
        return text.WithChanges(new TextChange(new TextSpan(line.Start + insert, 0), insertion));
    }

    private static bool SamePath(string? candidate, string path)
    {
        if (string.IsNullOrEmpty(candidate))
        {
            return false;
        }

        if (string.Equals(candidate, path, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return string.Equals(Path.GetFullPath(candidate), Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase);
    }
}
