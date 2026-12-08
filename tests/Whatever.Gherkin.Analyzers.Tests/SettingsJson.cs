namespace Whatever.Gherkin.Analyzers.Tests;

internal static class SettingsJson
{
    public static string Create(string? projectPrefix = null, string[]? serviceNames = null)
    {
        var properties = new List<string>();
        if (projectPrefix is not null)
        {
            properties.Add("\"projectPrefix\": " + System.Text.Json.JsonSerializer.Serialize(projectPrefix));
        }

        if (serviceNames is not null)
        {
            properties.Add("\"serviceNames\": " + System.Text.Json.JsonSerializer.Serialize(serviceNames));
        }

        return "{\n  " + string.Join(",\n  ", properties) + "\n}\n";
    }
}
