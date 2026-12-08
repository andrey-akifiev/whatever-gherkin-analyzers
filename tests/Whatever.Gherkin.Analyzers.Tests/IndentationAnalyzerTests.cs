using System.Collections.Immutable;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;

namespace Whatever.Gherkin.Analyzers.Tests;

public class IndentationAnalyzerTests
{
    private const string ValidFeature = """"
        @feature
        Feature: Guess the word
          A description is not checked

          @fast
          Background:
            Given the game exists

          # comments are not checked
          Scenario: Maker starts a game
            When the Maker starts a game
            Then the Maker waits for a Breaker to join

          Rule: scoring

            @nested
            Scenario: points
              Given a point
                | value |
                | 1 |
              And another
              But not this
                """
              note
                """

            Scenario Outline: add
              Given <a>

              @rows
              Examples:
                | a |
                | 1 |
        """";

    [Fact]
    public async Task Nested_keywords_at_two_space_levels_are_accepted()
    {
        var diagnostics = await AnalyzeAsync(ValidFeature);

        Assert.Empty(diagnostics);
    }

    [Fact]
    public async Task Scenario_at_column_zero_is_reported()
    {
        const string content = """
            Feature: F

            Scenario: S
                Given x
            """;

        var diagnostic = Assert.Single(await AnalyzeAsync(content));

        Assert.Equal("Scenario is indented by 0 spaces; expected 2", diagnostic.GetMessage());
        Assert.Equal("2", diagnostic.Properties[GherkinDiagnostics.IndentProperty]);
        Assert.Equal(2, diagnostic.Location.GetLineSpan().StartLinePosition.Line);
        Assert.Equal("Scenario:", TextAt(content, diagnostic));
    }

    [Theory]
    [InlineData("    Scenario: S\n    Given x", "Scenario", 4, 2)]
    [InlineData("  Scenario: S\n  Given x", "Given", 2, 4)]
    [InlineData("  Scenario: S\n      Given x", "Given", 6, 4)]
    [InlineData("  Scenario: S\n    Given x\n      And y", "And", 6, 4)]
    public async Task Keyword_indent_must_match_its_level(string body, string keyword, int actual, int expected)
    {
        var diagnostic = Assert.Single(await AnalyzeAsync("Feature: F\n\n" + body + "\n"));

        Assert.Equal($"{keyword} is indented by {actual} spaces; expected {expected}", diagnostic.GetMessage());
        Assert.Equal(expected.ToString(), diagnostic.Properties[GherkinDiagnostics.IndentProperty]);
    }

    [Fact]
    public async Task Feature_keyword_must_start_at_column_zero()
    {
        const string content = """
              Feature: F

              Scenario: S
                Given x
            """;

        var diagnostic = Assert.Single(await AnalyzeAsync(content));

        Assert.Equal("Feature is indented by 2 spaces; expected 0", diagnostic.GetMessage());
    }

    [Fact]
    public async Task Tab_indent_is_counted_as_one_character()
    {
        var diagnostic = Assert.Single(await AnalyzeAsync("Feature: F\n\n\tScenario: S\n    Given x\n"));

        Assert.Equal("Scenario is indented by 1 spaces; expected 2", diagnostic.GetMessage());
    }

    [Fact]
    public async Task Background_steps_use_the_background_level()
    {
        const string content = """
            Feature: F

            Background:
              Given setup

              Scenario: S
                Given x
            """;

        var messages = Messages(await AnalyzeAsync(content));

        Assert.Equal(
            [
                "Background is indented by 0 spaces; expected 2",
                "Given is indented by 2 spaces; expected 4",
            ],
            messages);
    }

    [Fact]
    public async Task Scenario_under_a_rule_is_indented_under_the_rule()
    {
        const string content = """
            Feature: F

              Rule: group

              Scenario: S
                Given x
            """;

        var messages = Messages(await AnalyzeAsync(content));

        Assert.Equal(
            [
                "Scenario is indented by 2 spaces; expected 4",
                "Given is indented by 4 spaces; expected 6",
            ],
            messages);
    }

    [Fact]
    public async Task Examples_and_its_rows_indent_under_the_scenario()
    {
        const string content = """
            Feature: F

              Scenario Outline: add
                Given <n>
              Examples:
                | n |
                | 1 |
            """;

        var messages = Messages(await AnalyzeAsync(content));

        Assert.Equal(
            [
                "Examples is indented by 2 spaces; expected 4",
                "Table row is indented by 4 spaces; expected 6",
                "Table row is indented by 4 spaces; expected 6",
            ],
            messages);
    }

    [Fact]
    public async Task Step_table_indents_under_the_step()
    {
        const string content = """
            Feature: F

              Scenario: S
                Given values:
                | a |
            """;

        var diagnostic = Assert.Single(await AnalyzeAsync(content));

        Assert.Equal("Table row is indented by 4 spaces; expected 6", diagnostic.GetMessage());
    }

    [Fact]
    public async Task Doc_string_delimiters_indent_under_the_step_and_content_is_ignored()
    {
        const string content = """"
            Feature: F

              Scenario: S
                Given a doc:
                """
            hello
                """
            """";

        var messages = Messages(await AnalyzeAsync(content));

        Assert.Equal(
            [
                "Doc string is indented by 4 spaces; expected 6",
                "Doc string is indented by 4 spaces; expected 6",
            ],
            messages);
    }

    [Fact]
    public async Task A_backtick_doc_string_uses_the_same_indent_as_a_quoted_doc_string()
    {
        const string content = """
            Feature: F

              Scenario: S
                Given a doc:
                ```
            hello
                ```
            """;

        var messages = Messages(await AnalyzeAsync(content));

        Assert.Equal(
            [
                "Doc string is indented by 4 spaces; expected 6",
                "Doc string is indented by 4 spaces; expected 6",
            ],
            messages);
    }

    [Fact]
    public async Task Tag_on_its_own_line_matches_the_following_element()
    {
        const string content = """
            @feature
            Feature: F

            @slow
              Scenario: S
                Given x
            """;

        var diagnostic = Assert.Single(await AnalyzeAsync(content));

        Assert.Equal("Tag is indented by 0 spaces; expected 2", diagnostic.GetMessage());
        Assert.Equal(3, diagnostic.Location.GetLineSpan().StartLinePosition.Line);
    }

    [Fact]
    public async Task Later_tags_on_the_same_line_are_not_checked()
    {
        const string content = """
            Feature: F

              @a @b
              Scenario: S
                Given x
            """;

        Assert.Empty(await AnalyzeAsync(content));
    }

    [Fact]
    public async Task Localized_keyword_is_named_in_the_diagnostic()
    {
        const string content = """
            # language: de
            Funktionalität: Anmeldung

            Szenario: Erfolg
                Angenommen etwas
            """;

        var diagnostic = Assert.Single(await AnalyzeAsync(content));

        Assert.Equal("Szenario is indented by 0 spaces; expected 2", diagnostic.GetMessage());
    }

    [Fact]
    public async Task Unparseable_file_has_no_indentation_diagnostic()
    {
        Assert.Empty(await AnalyzeAsync("this is not gherkin\n"));
    }

    [Fact]
    public async Task Non_feature_file_is_ignored()
    {
        var diagnostics = await AnalyzeAsync(("Notes.txt", "Scenario: S\n"));

        Assert.Empty(diagnostics);
    }

    [Fact]
    public async Task Only_the_misindented_file_is_reported()
    {
        var diagnostics = await AnalyzeAsync(
            ("Good.feature", "Feature: F\n\n  Scenario: S\n    Given x\n"),
            ("Bad.feature", "Feature: F\n\nScenario: S\n    Given x\n"));

        var diagnostic = Assert.Single(diagnostics);
        Assert.EndsWith("Bad.feature", diagnostic.Location.GetLineSpan().Path);
    }

    [Fact]
    public async Task Feature_extension_match_is_case_insensitive()
    {
        var diagnostics = await AnalyzeAsync(("Login.FEATURE", "Feature: F\n\nScenario: S\n    Given x\n"));

        Assert.Single(diagnostics);
    }

    private static IReadOnlyList<string> Messages(ImmutableArray<Diagnostic> diagnostics) =>
        diagnostics
            .OrderBy(diagnostic => diagnostic.Location.GetLineSpan().StartLinePosition.Line)
            .ThenBy(diagnostic => diagnostic.Location.GetLineSpan().StartLinePosition.Character)
            .Select(diagnostic => diagnostic.GetMessage())
            .ToArray();

    private static string TextAt(string content, Diagnostic diagnostic)
    {
        var span = diagnostic.Location.SourceSpan;
        return content.Substring(span.Start, span.Length);
    }

    private static Task<ImmutableArray<Diagnostic>> AnalyzeAsync(string content) =>
        AnalyzeAsync(("Login.feature", content));

    private static async Task<ImmutableArray<Diagnostic>> AnalyzeAsync(params (string Path, string Content)[] files)
    {
        var compilation = CSharpCompilation.Create(
            "IndentationAnalyzerTests",
            [CSharpSyntaxTree.ParseText(string.Empty)],
            options: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        var additionalFiles = files
            .Select(file => (AdditionalText)new InMemoryAdditionalText(file.Path, SourceText.From(file.Content, Encoding.UTF8)))
            .ToImmutableArray();
        var diagnostics = await compilation
            .WithAnalyzers(ImmutableArray.Create<DiagnosticAnalyzer>(new IndentationAnalyzer()), new AnalyzerOptions(additionalFiles))
            .GetAnalyzerDiagnosticsAsync();
        return diagnostics.Where(diagnostic => diagnostic.Id == GherkinDiagnostics.IndentationDiagnosticId).ToImmutableArray();
    }
}
