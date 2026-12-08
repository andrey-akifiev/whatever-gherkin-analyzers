using System.Collections.Immutable;
using System.Globalization;
using System.Text;
using Microsoft.CodeAnalysis;

namespace Whatever.Gherkin.Analyzers;

internal sealed class RoslynSettings
{
    private RoslynSettings(
        AdditionalText? file,
        string? jsonError,
        string? projectPrefix,
        string? projectPrefixError,
        IReadOnlyList<string>? serviceNames,
        string? serviceNamesError)
    {
        File = file;
        JsonError = jsonError;
        ProjectPrefix = projectPrefix;
        ProjectPrefixError = projectPrefixError;
        ServiceNames = serviceNames;
        ServiceNamesError = serviceNamesError;
    }

    public AdditionalText? File { get; }

    public string? JsonError { get; }

    public string? ProjectPrefix { get; }

    public string? ProjectPrefixError { get; }

    public IReadOnlyList<string>? ServiceNames { get; }

    public string? ServiceNamesError { get; }

    public static RoslynSettings Read(ImmutableArray<AdditionalText> additionalFiles, string featurePath, CancellationToken cancellationToken)
    {
        var file = Find(additionalFiles, featurePath);
        if (file is null)
        {
            return new RoslynSettings(null, null, null, null, null, null);
        }

        var text = file.GetText(cancellationToken);
        if (text is null)
        {
            return new RoslynSettings(file, "roslynsettings.json could not be read.", null, null, null, null);
        }

        if (!TryRead(text.ToString(), out var projectPrefix, out var projectPrefixError, out var serviceNames, out var serviceNamesError, out var jsonError))
        {
            return new RoslynSettings(file, jsonError ?? "roslynsettings.json is not valid JSON.", null, null, null, null);
        }

        return new RoslynSettings(file, null, projectPrefix, projectPrefixError, serviceNames, serviceNamesError);
    }

    private static AdditionalText? Find(ImmutableArray<AdditionalText> additionalFiles, string featurePath)
    {
        if (additionalFiles.IsDefaultOrEmpty)
        {
            return null;
        }

        var featureDirectory = DirectoryOf(featurePath);
        AdditionalText? best = null;
        var bestLength = -1;
        foreach (var file in additionalFiles)
        {
            if (!string.Equals(Path.GetFileName(file.Path), GherkinDiagnostics.SettingsFileName, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var directory = DirectoryOf(file.Path);
            if (!AppliesTo(directory, featureDirectory) || directory.Length <= bestLength)
            {
                continue;
            }

            best = file;
            bestLength = directory.Length;
        }

        return best;
    }

    private static bool AppliesTo(string settingsDirectory, string featureDirectory)
    {
        if (settingsDirectory.Length == 0)
        {
            return true;
        }

        if (IsSameOrChild(settingsDirectory, featureDirectory))
        {
            return true;
        }

        if (featureDirectory.Length <= settingsDirectory.Length)
        {
            return false;
        }

        var boundary = featureDirectory.Length - settingsDirectory.Length;
        if (featureDirectory[boundary - 1] != Path.DirectorySeparatorChar)
        {
            return false;
        }

        return string.Compare(
            featureDirectory,
            boundary,
            settingsDirectory,
            0,
            settingsDirectory.Length,
            StringComparison.OrdinalIgnoreCase) == 0;
    }

    private static bool IsSameOrChild(string parent, string child)
    {
        if (string.Equals(parent, child, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return child.StartsWith(parent + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }

    private static string DirectoryOf(string path)
    {
        var directory = Path.GetDirectoryName(path);
        if (string.IsNullOrEmpty(directory))
        {
            return string.Empty;
        }

        var normalized = directory.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar);
        if (normalized.Length == 1 && normalized[0] == Path.DirectorySeparatorChar)
        {
            return normalized;
        }

        return normalized.TrimEnd(Path.DirectorySeparatorChar);
    }

    private static bool TryRead(
        string json,
        out string? projectPrefix,
        out string? projectPrefixError,
        out IReadOnlyList<string>? serviceNames,
        out string? serviceNamesError,
        out string? jsonError)
    {
        projectPrefix = null;
        projectPrefixError = null;
        serviceNames = null;
        serviceNamesError = null;
        var index = 0;
        if (json.Length > 0 && json[0] == '\uFEFF')
        {
            index = 1;
        }

        Skip(json, ref index);
        if (index >= json.Length || json[index] != '{')
        {
            jsonError = "roslynsettings.json must contain a JSON object.";
            return false;
        }

        index++;
        Skip(json, ref index);
        if (index < json.Length && json[index] == '}')
        {
            jsonError = null;
            return true;
        }

        while (index < json.Length)
        {
            Skip(json, ref index);
            if (!TryReadString(json, ref index, out var key, out jsonError))
            {
                return false;
            }

            Skip(json, ref index);
            if (index >= json.Length || json[index] != ':')
            {
                jsonError = "roslynsettings.json is not valid JSON.";
                return false;
            }

            index++;
            Skip(json, ref index);
            if (string.Equals(key, GherkinDiagnostics.ProjectPrefixSettingName, StringComparison.Ordinal))
            {
                if (!TryReadProjectPrefix(json, ref index, out projectPrefix, out projectPrefixError, out jsonError))
                {
                    return false;
                }
            }
            else if (string.Equals(key, GherkinDiagnostics.ServiceNamesSettingName, StringComparison.Ordinal))
            {
                if (!TryReadServiceNames(json, ref index, out serviceNames, out serviceNamesError, out jsonError))
                {
                    return false;
                }
            }
            else if (!TrySkipValue(json, ref index, out jsonError))
            {
                return false;
            }

            Skip(json, ref index);
            if (index < json.Length && json[index] == ',')
            {
                index++;
                continue;
            }

            if (index < json.Length && json[index] == '}')
            {
                index++;
                Skip(json, ref index);
                if (index != json.Length)
                {
                    jsonError = "roslynsettings.json is not valid JSON.";
                    return false;
                }

                jsonError = null;
                return true;
            }

            jsonError = "roslynsettings.json is not valid JSON.";
            return false;
        }

        jsonError = "roslynsettings.json is not valid JSON.";
        return false;
    }

    private static bool TryReadProjectPrefix(
        string json,
        ref int index,
        out string? projectPrefix,
        out string? projectPrefixError,
        out string? jsonError)
    {
        projectPrefix = null;
        projectPrefixError = null;
        if (index >= json.Length || json[index] != '"')
        {
            if (!TrySkipValue(json, ref index, out jsonError))
            {
                return false;
            }

            projectPrefixError = "projectPrefix must be a string.";
            return true;
        }

        if (!TryReadString(json, ref index, out var value, out jsonError))
        {
            return false;
        }

        if (string.IsNullOrWhiteSpace(value))
        {
            projectPrefixError = "projectPrefix must not be empty.";
            return true;
        }

        projectPrefix = value.Trim();
        return true;
    }

    private static bool TryReadServiceNames(
        string json,
        ref int index,
        out IReadOnlyList<string>? serviceNames,
        out string? serviceNamesError,
        out string? jsonError)
    {
        serviceNames = null;
        serviceNamesError = null;
        if (index >= json.Length || json[index] != '[')
        {
            if (!TrySkipValue(json, ref index, out jsonError))
            {
                return false;
            }

            serviceNamesError = "serviceNames must be an array of strings.";
            return true;
        }

        index++;
        var names = new List<string>();
        Skip(json, ref index);
        if (index < json.Length && json[index] == ']')
        {
            index++;
            serviceNamesError = "serviceNames must contain at least one name.";
            jsonError = null;
            return true;
        }

        while (index < json.Length)
        {
            Skip(json, ref index);
            if (index >= json.Length || json[index] != '"')
            {
                jsonError = "serviceNames must be an array of strings.";
                return false;
            }

            if (!TryReadString(json, ref index, out var name, out jsonError))
            {
                return false;
            }

            if (string.IsNullOrWhiteSpace(name))
            {
                serviceNamesError = "serviceNames must not contain an empty name.";
            }
            else
            {
                names.Add(name.Trim());
            }

            Skip(json, ref index);
            if (index < json.Length && json[index] == ',')
            {
                index++;
                continue;
            }

            if (index < json.Length && json[index] == ']')
            {
                index++;
                if (serviceNamesError is null)
                {
                    serviceNames = names;
                }

                jsonError = null;
                return true;
            }

            jsonError = "roslynsettings.json is not valid JSON.";
            return false;
        }

        jsonError = "roslynsettings.json is not valid JSON.";
        return false;
    }

    private static bool TrySkipValue(string json, ref int index, out string? error)
    {
        if (index >= json.Length)
        {
            error = "roslynsettings.json is not valid JSON.";
            return false;
        }

        if (json[index] == '"')
        {
            return TryReadString(json, ref index, out _, out error);
        }

        var current = json[index];
        if (current == '{')
        {
            return TrySkipContainer(json, ref index, '{', '}', out error);
        }

        if (current == '[')
        {
            return TrySkipContainer(json, ref index, '[', ']', out error);
        }

        if (current is 't' or 'f' or 'n' or '-' || char.IsDigit(current))
        {
            while (index < json.Length && json[index] is not (',' or '}' or ']' or ' ' or '\t' or '\r' or '\n'))
            {
                index++;
            }

            error = null;
            return true;
        }

        error = "roslynsettings.json is not valid JSON.";
        return false;
    }

    private static bool TrySkipContainer(string json, ref int index, char open, char close, out string? error)
    {
        var depth = 0;
        while (index < json.Length)
        {
            var current = json[index];
            if (current == '"')
            {
                if (!TryReadString(json, ref index, out _, out error))
                {
                    return false;
                }

                continue;
            }

            index++;
            if (current == open)
            {
                depth++;
            }
            else if (current == close)
            {
                depth--;
                if (depth == 0)
                {
                    error = null;
                    return true;
                }
            }
        }

        error = "roslynsettings.json is not valid JSON.";
        return false;
    }

    private static bool TryReadString(string json, ref int index, out string value, out string? error)
    {
        value = string.Empty;
        if (index >= json.Length || json[index] != '"')
        {
            error = "roslynsettings.json is not valid JSON.";
            return false;
        }

        index++;
        var builder = new StringBuilder();
        while (index < json.Length)
        {
            var current = json[index++];
            if (current == '"')
            {
                value = builder.ToString();
                error = null;
                return true;
            }

            if (current == '\\')
            {
                if (index >= json.Length)
                {
                    error = "roslynsettings.json is not valid JSON.";
                    return false;
                }

                if (!TryAppendEscape(json, ref index, builder, out error))
                {
                    return false;
                }

                continue;
            }

            if (current < ' ')
            {
                error = "roslynsettings.json is not valid JSON.";
                return false;
            }

            builder.Append(current);
        }

        error = "roslynsettings.json is not valid JSON.";
        return false;
    }

    private static bool TryAppendEscape(string json, ref int index, StringBuilder builder, out string? error)
    {
        var escaped = json[index++];
        switch (escaped)
        {
            case '"':
            case '\\':
            case '/':
                builder.Append(escaped);
                break;
            case 'b':
                builder.Append('\b');
                break;
            case 'f':
                builder.Append('\f');
                break;
            case 'n':
                builder.Append('\n');
                break;
            case 'r':
                builder.Append('\r');
                break;
            case 't':
                builder.Append('\t');
                break;
            case 'u':
                if (index + 4 > json.Length
                    || !ushort.TryParse(json.Substring(index, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var code))
                {
                    error = "roslynsettings.json is not valid JSON.";
                    return false;
                }

                index += 4;
                builder.Append((char)code);
                break;
            default:
                error = "roslynsettings.json is not valid JSON.";
                return false;
        }

        error = null;
        return true;
    }

    private static void Skip(string json, ref int index)
    {
        while (index < json.Length && char.IsWhiteSpace(json[index]))
        {
            index++;
        }
    }
}
