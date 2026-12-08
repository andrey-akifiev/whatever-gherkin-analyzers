using System.Collections.Immutable;
using global::Gherkin;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;
using Feature = global::Gherkin.Ast.Feature;
using GherkinLocation = global::Gherkin.Ast.Location;

namespace Whatever.Gherkin.Analyzers;

internal readonly struct ParseFailure
{
    public ParseFailure(string message, GherkinLocation? location)
    {
        Message = message;
        Location = location;
    }

    public string Message { get; }

    public GherkinLocation? Location { get; }
}

internal readonly struct FeatureRead
{
    public FeatureRead(SourceText? text, Feature? feature, ImmutableArray<ParseFailure> failures)
    {
        Text = text;
        Feature = feature;
        Failures = failures;
    }

    public SourceText? Text { get; }

    public Feature? Feature { get; }

    public ImmutableArray<ParseFailure> Failures { get; }
}

/// <summary>
/// Parses one feature file. A parse failure returns the source text and the parser errors, and no feature.
/// Only <see cref="ProjectPrefixAnalyzer"/> reports those errors as WEGA002.
/// </summary>
internal static class GherkinFeatureReader
{
    public static FeatureRead Read(AdditionalText file, CancellationToken cancellationToken)
    {
        var text = file.GetText(cancellationToken);
        if (text is null)
        {
            return new FeatureRead(null, null, ImmutableArray.Create(new ParseFailure("file content is not available", null)));
        }

        try
        {
            using var reader = new StringReader(text.ToString());
            var document = new Parser().Parse(reader);
            if (document.Feature is not Feature feature)
            {
                return new FeatureRead(text, null, ImmutableArray.Create(new ParseFailure("the file does not contain a Feature", null)));
            }

            return new FeatureRead(text, feature, ImmutableArray<ParseFailure>.Empty);
        }
        catch (CompositeParserException exception)
        {
            if (exception.Errors.Count() == 0)
            {
                return new FeatureRead(text, null, ImmutableArray.Create(new ParseFailure(exception.Message, null)));
            }

            return new FeatureRead(
                text,
                null,
                exception.Errors.Select(error => new ParseFailure(error.Message, error.Location)).ToImmutableArray());
        }
        catch (ParserException exception)
        {
            return new FeatureRead(text, null, ImmutableArray.Create(new ParseFailure(exception.Message, exception.Location)));
        }
    }

    public static Location CreateTitleLocation(string path, SourceText text, int lineNumber, string? title)
    {
        title ??= string.Empty;
        if (lineNumber <= 0 || text.Lines.Count == 0)
        {
            return CreatePointLocation(path, text, line: 1, column: 1);
        }

        var line = text.Lines[Clamp(lineNumber - 1, 0, text.Lines.Count - 1)];
        var lineText = text.ToString(line.Span);
        var colonIndex = lineText.IndexOf(':');
        var searchFrom = colonIndex >= 0 ? colonIndex + 1 : 0;
        if (title.Length > 0 && searchFrom < lineText.Length)
        {
            var titleIndex = lineText.IndexOf(title, searchFrom, StringComparison.Ordinal);
            if (titleIndex >= 0)
            {
                var span = new TextSpan(line.Start + titleIndex, title.Length);
                return Location.Create(path, span, text.Lines.GetLinePositionSpan(span));
            }
        }

        return Location.Create(path, line.Span, text.Lines.GetLinePositionSpan(line.Span));
    }

    public static Location CreatePointLocation(string path, SourceText? text, int line, int column)
    {
        if (text is null || text.Length == 0 || text.Lines.Count == 0)
        {
            return Location.Create(path, new TextSpan(0, 0), new LinePositionSpan(new LinePosition(0, 0), new LinePosition(0, 0)));
        }

        var textLine = text.Lines[Clamp(line - 1, 0, text.Lines.Count - 1)];
        var columnIndex = Clamp(column <= 0 ? 0 : column - 1, 0, textLine.Span.Length);
        var span = new TextSpan(textLine.Start + columnIndex, 0);
        return Location.Create(path, span, text.Lines.GetLinePositionSpan(span));
    }

    public static Location CreateSettingsLocation(AdditionalText settingsFile, string? propertyName, CancellationToken cancellationToken)
    {
        var text = settingsFile.GetText(cancellationToken);
        if (text is null || text.Length == 0)
        {
            return CreatePointLocation(settingsFile.Path, text, line: 1, column: 1);
        }

        if (propertyName is { Length: > 0 })
        {
            var property = text.ToString().IndexOf(propertyName, StringComparison.Ordinal);
            if (property >= 0)
            {
                var span = new TextSpan(property, propertyName.Length);
                return Location.Create(settingsFile.Path, span, text.Lines.GetLinePositionSpan(span));
            }
        }

        var line = text.Lines[0];
        return Location.Create(settingsFile.Path, line.Span, text.Lines.GetLinePositionSpan(line.Span));
    }

    private static int Clamp(int value, int min, int max)
    {
        if (value < min)
        {
            return min;
        }

        return value > max ? max : value;
    }
}
