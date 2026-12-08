using Microsoft.CodeAnalysis.Text;

namespace Whatever.Gherkin.Analyzers;

internal sealed class ParsedTable
{
    public ParsedTable(bool examples, IReadOnlyList<ParsedRow> rows)
    {
        Examples = examples;
        Rows = rows;
    }

    public bool Examples { get; }

    public IReadOnlyList<ParsedRow> Rows { get; }
}

internal sealed class ParsedRow
{
    public ParsedRow(TextSpan span, LinePositionSpan lineSpan, IReadOnlyList<ParsedCell> cells)
    {
        Span = span;
        LineSpan = lineSpan;
        Cells = cells;
    }

    public TextSpan Span { get; }

    public LinePositionSpan LineSpan { get; }

    public IReadOnlyList<ParsedCell> Cells { get; }
}

internal sealed class ParsedCell
{
    public ParsedCell(string value, TextSpan span, LinePositionSpan lineSpan)
    {
        Value = value;
        Span = span;
        LineSpan = lineSpan;
    }

    public string Value { get; }

    public TextSpan Span { get; }

    public LinePositionSpan LineSpan { get; }
}

/// <summary>
/// Reads pipe tables from feature text. The Gherkin parser rejects a jagged table, so width checks use this scan even when <see cref="GherkinFeatureReader.Read"/> has no feature.
/// A table after an Examples keyword is an Examples table. Pipe lines inside a doc string are not a table.
/// </summary>
internal static class GherkinTables
{
    public static IReadOnlyList<ParsedTable> Scan(SourceText text, string? language)
    {
        var tables = new List<ParsedTable>();
        var rows = new List<ParsedRow>();
        var rowsAreExamples = false;
        var expectingExamples = false;
        var seenExamplesTable = false;
        var inDocString = false;
        var delimiter = "\"\"\"";

        void Flush()
        {
            if (rows.Count == 0)
            {
                return;
            }

            tables.Add(new ParsedTable(rowsAreExamples, rows.ToArray()));
            rows = new List<ParsedRow>();
        }

        foreach (var line in text.Lines)
        {
            var lineText = text.ToString(line.Span);
            var indent = 0;
            while (indent < lineText.Length && lineText[indent] is ' ' or '\t')
            {
                indent++;
            }

            var trimmed = lineText.Substring(indent).Trim();
            if (inDocString)
            {
                if (trimmed.StartsWith(delimiter, StringComparison.Ordinal)
                    && trimmed.Substring(delimiter.Length).Trim().Length == 0)
                {
                    inDocString = false;
                }

                continue;
            }

            if (trimmed.StartsWith("\"\"\"", StringComparison.Ordinal) || trimmed.StartsWith("```", StringComparison.Ordinal))
            {
                delimiter = trimmed.StartsWith("```", StringComparison.Ordinal) ? "```" : "\"\"\"";
                inDocString = true;
                Flush();
                continue;
            }

            if (trimmed.Length == 0 || trimmed[0] == '#')
            {
                Flush();
                continue;
            }

            if (GherkinDialects.IsExamplesLine(language, trimmed))
            {
                Flush();
                expectingExamples = true;
                seenExamplesTable = false;
                continue;
            }

            if (trimmed[0] == '|')
            {
                if (rows.Count == 0)
                {
                    rowsAreExamples = expectingExamples;
                }

                if (TryParseRow(text, line, lineText, out var row))
                {
                    if (expectingExamples)
                    {
                        seenExamplesTable = true;
                    }

                    rows.Add(row);
                }

                continue;
            }

            Flush();
            if (GherkinDialects.IsBlockReset(language, trimmed) || seenExamplesTable)
            {
                expectingExamples = false;
                seenExamplesTable = false;
            }
        }

        Flush();
        return tables;
    }

    private static bool TryParseRow(SourceText text, TextLine line, string lineText, out ParsedRow row)
    {
        row = null!;
        var pipes = new List<int>();
        for (var index = 0; index < lineText.Length; index++)
        {
            if (lineText[index] == '|' && (index == 0 || lineText[index - 1] != '\\'))
            {
                pipes.Add(index);
            }
        }

        if (pipes.Count < 2)
        {
            return false;
        }

        var cells = new List<ParsedCell>();
        for (var pipe = 0; pipe < pipes.Count - 1; pipe++)
        {
            var innerStart = pipes[pipe] + 1;
            var innerEnd = pipes[pipe + 1];
            var valueStart = innerStart;
            var valueEnd = innerEnd;
            while (valueStart < valueEnd && char.IsWhiteSpace(lineText[valueStart]))
            {
                valueStart++;
            }

            while (valueEnd > valueStart && char.IsWhiteSpace(lineText[valueEnd - 1]))
            {
                valueEnd--;
            }

            var value = lineText.Substring(valueStart, valueEnd - valueStart);
            int spanStart;
            int spanLength;
            if (value.Length == 0)
            {
                spanStart = innerStart;
                spanLength = Math.Max(1, innerEnd - innerStart);
                if (line.Start + spanStart + spanLength > line.End)
                {
                    spanLength = Math.Max(0, line.End - (line.Start + spanStart));
                }
            }
            else
            {
                spanStart = valueStart;
                spanLength = value.Length;
            }

            var span = new TextSpan(line.Start + spanStart, spanLength);
            cells.Add(new ParsedCell(value, span, text.Lines.GetLinePositionSpan(span)));
        }

        var rowSpan = TextSpan.FromBounds(line.Start + pipes[0], line.Start + pipes[pipes.Count - 1] + 1);
        row = new ParsedRow(rowSpan, text.Lines.GetLinePositionSpan(rowSpan), cells);
        return true;
    }
}
