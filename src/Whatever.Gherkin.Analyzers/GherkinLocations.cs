using Microsoft.CodeAnalysis.Text;
using GherkinStep = global::Gherkin.Ast.Step;
using GherkinTag = global::Gherkin.Ast.Tag;

namespace Whatever.Gherkin.Analyzers;

/// <summary>
/// Maps Gherkin locations onto the feature source. Keyword and tag spans cover the token only.
/// </summary>
internal static class GherkinLocations
{
    public static bool TryKeywordSpan(SourceText text, GherkinStep step, out TextSpan span, out string keyword)
    {
        span = default;
        keyword = (step.Keyword ?? string.Empty).TrimEnd();
        if (keyword.Length == 0 || step.Location.Line <= 0 || step.Location.Line > text.Lines.Count)
        {
            return false;
        }

        var line = text.Lines[step.Location.Line - 1];
        var start = line.Start + Math.Max(0, step.Location.Column - 1);
        if (start < line.Start || start + keyword.Length > line.End)
        {
            return false;
        }

        span = new TextSpan(start, keyword.Length);
        return true;
    }

    public static bool TryTagSpan(SourceText text, GherkinTag tag, out TextSpan span, out string token)
    {
        span = default;
        token = string.Empty;
        if (tag.Location.Line <= 0 || tag.Location.Line > text.Lines.Count)
        {
            return false;
        }

        var line = text.Lines[tag.Location.Line - 1];
        var column = tag.Location.Column <= 0 ? 1 : tag.Location.Column;
        var start = line.Start + column - 1;
        if (start < line.Start || start >= line.End)
        {
            return false;
        }

        var end = start;
        while (end < line.End && text[end] is not (' ' or '\t'))
        {
            end++;
        }

        if (end == start)
        {
            return false;
        }

        span = TextSpan.FromBounds(start, end);
        token = text.ToString(span);
        return true;
    }

    public static int DescriptionLineCount(string? description)
    {
        if (description is not { Length: > 0 } descriptionText)
        {
            return 0;
        }

        var normalized = descriptionText.Replace("\r\n", "\n").TrimEnd('\n');
        if (normalized.Length == 0)
        {
            return 0;
        }

        var count = 1;
        foreach (var character in normalized)
        {
            if (character == '\n')
            {
                count++;
            }
        }

        return count;
    }

    public static int BodyIndent(global::Gherkin.Ast.Location location)
    {
        var column = location.Column <= 0 ? 0 : location.Column - 1;
        return column + 2;
    }
}
