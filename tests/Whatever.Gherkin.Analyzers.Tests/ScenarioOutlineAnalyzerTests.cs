using Microsoft.CodeAnalysis;

namespace Whatever.Gherkin.Analyzers.Tests;

public class ScenarioOutlineExamplesAnalyzerTests
{
    [Fact]
    public async Task A_complete_examples_table_is_accepted()
    {
        const string content = """
            Feature: F

              Scenario Outline: Sign in as <user>
                Given The user <user> exists

                Examples:
                  | user |
                  | Ada  |

              Scenario Template: Other
                Given The user <user> exists

                Scenarios:
                  | user |
                  | Bo   |
            """;

        Assert.Empty(await AnalyzeAsync(content));
    }

    [Fact]
    public async Task A_scenario_without_examples_is_accepted()
    {
        const string content = """
            Feature: F

              Scenario: Sign in
                Given The user exists
            """;

        Assert.Empty(await AnalyzeAsync(content));
    }

    [Theory]
    [InlineData("Scenario Outline")]
    [InlineData("Scenario Template")]
    public async Task An_outline_without_examples_is_reported(string keyword)
    {
        var content = "Feature: F\n\n  " + keyword + ": Sign in\n    Given The user exists\n";
        var diagnostic = Assert.Single(await AnalyzeAsync(content));

        Assert.Equal("Scenario Outline 'Sign in' must have an Examples table", diagnostic.GetMessage());
    }

    [Fact]
    public async Task An_examples_table_without_a_row_is_reported()
    {
        const string content = """
            Feature: F

              Scenario Outline: Sign in
                Given The user <user> exists

                Examples:
                  | user |
            """;

        var diagnostic = Assert.Single(await AnalyzeAsync(content));

        Assert.Equal("Scenario Outline 'Sign in' must have an Examples row", diagnostic.GetMessage());
    }

    [Fact]
    public async Task An_examples_row_must_match_the_header_width()
    {
        const string content = """
            Feature: F

              Scenario Outline: Sign in
                Given The user exists

                Examples:
                  | user | role |
                  | Ada  |
            """;

        var diagnostic = Assert.Single(await AnalyzeAsync(content));

        Assert.Equal("Examples row has 1 cell; expected 2", diagnostic.GetMessage());
    }

    [Fact]
    public async Task A_localized_outline_without_examples_is_reported()
    {
        const string content = """
            # language: de
            Funktionalität: F

              Szenariogrundriss: Anmeldung
                Angenommen Der Benutzer existiert
            """;

        var diagnostic = Assert.Single(await AnalyzeAsync(content));

        Assert.Equal("Scenario Outline 'Anmeldung' must have an Examples table", diagnostic.GetMessage());
    }

    private static Task<System.Collections.Immutable.ImmutableArray<Diagnostic>> AnalyzeAsync(string content) =>
        AnalyzerProbe.AnalyzeAsync(
            new ScenarioOutlineExamplesAnalyzer(),
            GherkinDiagnostics.ScenarioOutlineExamplesDiagnosticId,
            content);
}

public class ExamplesPlaceholderAnalyzerTests
{
    [Fact]
    public async Task Placeholders_in_the_scenario_name_steps_table_and_doc_string_are_accepted()
    {
        const string content = """"
            Feature: F

              Scenario Outline: Sign in as <user>
                Given The user <user> exists
                  | name   |
                  | <user> |
                  """
                  Hello <user>
                  """

                Examples:
                  | user |
                  | Ada  |
            """";

        Assert.Empty(await AnalyzeAsync(content));
    }

    [Fact]
    public async Task A_column_used_only_in_the_scenario_name_is_used()
    {
        const string content = """
            Feature: F

              Scenario Outline: Sign in as <user>
                Given The user exists

                Examples:
                  | user |
                  | Ada  |
            """;

        Assert.Empty(await AnalyzeAsync(content));
    }

    [Fact]
    public async Task A_placeholder_without_a_column_is_reported()
    {
        const string content = """
            Feature: F

              Scenario Outline: Sign in as <user>
                Given The user <name> exists

                Examples:
                  | name |
                  | Ada  |
            """;

        var diagnostic = Assert.Single(await AnalyzeAsync(content));

        Assert.Equal("Placeholder '<user>' is not an Examples column", diagnostic.GetMessage());
        Assert.Equal("<user>", TextAt(content, diagnostic));
    }

    [Fact]
    public async Task An_unused_column_is_reported()
    {
        const string content = """
            Feature: F

              Scenario Outline: Sign in
                Given The user <name> exists

                Examples:
                  | name | extra |
                  | Ada  | x     |
            """;

        var diagnostic = Assert.Single(await AnalyzeAsync(content));

        Assert.Equal("Examples column 'extra' is not used", diagnostic.GetMessage());
        Assert.Equal("extra", TextAt(content, diagnostic));
    }

    [Fact]
    public async Task A_placeholder_must_exist_in_every_examples_table()
    {
        const string content = """
            Feature: F

              Scenario Outline: Sign in as <user>
                Given The user exists

                Examples: known
                  | user |
                  | Ada  |

                Examples: other
                  | name |
                  | Bo   |
            """;

        var diagnostics = await AnalyzeAsync(content);

        Assert.Contains(diagnostics, diagnostic => diagnostic.GetMessage() == "Placeholder '<user>' is not an Examples column");
        Assert.Contains(diagnostics, diagnostic => diagnostic.GetMessage() == "Examples column 'name' is not used");
    }

    [Fact]
    public async Task A_regular_scenario_name_may_contain_angle_brackets()
    {
        const string content = """
            Feature: F

              Scenario: Sign in as <user>
                Given The user exists
            """;

        Assert.Empty(await AnalyzeAsync(content));
    }

    private static string TextAt(string content, Diagnostic diagnostic)
    {
        var span = diagnostic.Location.SourceSpan;
        return content.Substring(span.Start, span.Length);
    }

    private static Task<System.Collections.Immutable.ImmutableArray<Diagnostic>> AnalyzeAsync(string content) =>
        AnalyzerProbe.AnalyzeAsync(
            new ExamplesPlaceholderAnalyzer(),
            GherkinDiagnostics.ExamplesPlaceholderDiagnosticId,
            content);
}
