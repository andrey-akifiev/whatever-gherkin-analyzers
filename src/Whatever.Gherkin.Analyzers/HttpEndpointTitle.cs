namespace Whatever.Gherkin.Analyzers;

/// <summary>
/// Matches a feature title against <c>ServiceName &gt; EndpointName</c>, with an optional <c>&gt; description</c>.
/// The service name is a whole token: a letter, digit, <c>_</c>, or <c>-</c> on either side prevents a match.
/// The longest service name is tried first.
/// </summary>
public static class HttpEndpointTitle
{
    /// <summary>Returns true when <paramref name="title"/> contains one of <paramref name="serviceNames"/> followed by an endpoint.</summary>
    public static bool Contains(string title, IReadOnlyList<string> serviceNames)
    {
        foreach (var serviceName in serviceNames.OrderByDescending(name => name.Length))
        {
            if (serviceName.Length == 0)
            {
                continue;
            }

            var index = 0;
            while (index <= title.Length - serviceName.Length)
            {
                var found = title.IndexOf(serviceName, index, StringComparison.Ordinal);
                if (found < 0)
                {
                    break;
                }

                if (HasBoundaryBefore(title, found)
                    && HasSeparatorAfter(title, found + serviceName.Length)
                    && HasEndpoint(title, found + serviceName.Length))
                {
                    return true;
                }

                index = found + 1;
            }
        }

        return false;
    }

    /// <summary>
    /// Rewrites <paramref name="title"/> so it contains <paramref name="serviceName"/> followed by the existing endpoint, or <c>EndpointName</c> when the title has none.
    /// A leading <c>[prefix]</c> is kept.
    /// </summary>
    public static string ApplyServiceName(string title, string serviceName)
    {
        var trimmed = title.Trim();
        string? bracket = null;
        var rest = trimmed;
        if (trimmed.StartsWith("[", StringComparison.Ordinal))
        {
            var close = trimmed.IndexOf(']');
            if (close > 1)
            {
                bracket = trimmed.Substring(0, close + 1);
                rest = trimmed.Substring(close + 1).TrimStart();
            }
        }

        var separator = IndexOfSeparator(rest);
        var body = separator > 0 && rest.Substring(separator + 1).Trim().Length > 0
            ? serviceName + " > " + rest.Substring(separator + 1).TrimStart()
            : serviceName + " > EndpointName";
        return bracket is null ? body : bracket + " " + body;
    }

    private static bool HasBoundaryBefore(string title, int index) =>
        index == 0 || !IsNameCharacter(title[index - 1]);

    private static bool HasSeparatorAfter(string title, int index)
    {
        var cursor = index;
        while (cursor < title.Length && char.IsWhiteSpace(title[cursor]))
        {
            cursor++;
        }

        return cursor < title.Length && title[cursor] == '>';
    }

    private static bool HasEndpoint(string title, int nameLength)
    {
        var cursor = nameLength;
        while (cursor < title.Length && char.IsWhiteSpace(title[cursor]))
        {
            cursor++;
        }

        if (cursor >= title.Length || title[cursor] != '>')
        {
            return false;
        }

        cursor++;
        while (cursor < title.Length && char.IsWhiteSpace(title[cursor]))
        {
            cursor++;
        }

        if (cursor >= title.Length)
        {
            return false;
        }

        var rest = title.Substring(cursor);
        var separator = IndexOfSeparator(rest);
        if (separator < 0)
        {
            return rest.Trim().Length > 0;
        }

        var endpoint = rest.Substring(0, separator).Trim();
        var optional = rest.Substring(separator + 1).Trim();
        return endpoint.Length > 0 && optional.Length > 0;
    }

    private static int IndexOfSeparator(string text)
    {
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] == '>')
            {
                return i;
            }
        }

        return -1;
    }

    private static bool IsNameCharacter(char character) =>
        char.IsLetterOrDigit(character) || character is '_' or '-';
}
