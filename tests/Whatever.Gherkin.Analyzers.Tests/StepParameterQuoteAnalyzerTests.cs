using System.Collections.Immutable;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;

namespace Whatever.Gherkin.Analyzers.Tests;

public class StepParameterQuoteAnalyzerTests
{
    private const string Steps = """
        public class Steps
        {
            [Given("The user {string} signs in")]
            public void GivenUser(string name) {}

            [Given("The user {string} has role {string}")]
            public void GivenRole(string name, string role) {}

            [Given("The user's name is {string}")]
            public void GivenName(string name) {}

            [Given("The url is http://example.com/{string}")]
            public void GivenUrl(string path) {}

            [Given("The user has a/an {string}")]
            public void GivenArticle(string item) {}

            [Given("The user has (an ){string}")]
            public void GivenOptional(string item) {}

            [When("The count is {int}")]
            public void WhenCount(int count) {}

            [Given("The user {word} exists")]
            public void GivenWord(string name) {}

            [Then(@"^the message is ""(.*)""$")]
            public void ThenDouble(string message) {}

            [Then(@"^the note is '(.*)'$")]
            public void ThenSingle(string note) {}

            [Given("The user's account is open")]
            public void GivenAccount() {}

            [StepDefinition("The label is {string}")]
            public void Label(string label) {}
        }
        """;

    [Fact]
    public async Task Double_quoted_string_parameters_are_accepted()
    {
        const string content = """
            Feature: F

              Background:
                Given The user "Ada" signs in

              Scenario: S
                When The count is 5
                Then the message is "hello"
                And The user "Ada" has role "admin"
                But The user's name is "Ada"
            """;

        Assert.Empty(await AnalyzeAsync(content));
    }

    [Theory]
    [InlineData("Given", "The user 'Ada' signs in", "'Ada'")]
    [InlineData("When", "The user 'Ada' signs in", "'Ada'")]
    [InlineData("Then", "The user 'Ada' signs in", "'Ada'")]
    [InlineData("And", "The user 'Ada' signs in", "'Ada'")]
    [InlineData("But", "The user 'Ada' signs in", "'Ada'")]
    [InlineData("*", "The user 'Ada' signs in", "'Ada'")]
    public async Task A_single_quoted_string_parameter_is_reported(string keyword, string text, string parameter)
    {
        var content = "Feature: F\n\n  Scenario: S\n    " + keyword + " " + text + "\n";
        var diagnostic = Assert.Single(await AnalyzeAsync(content));

        Assert.Equal($"String parameter {parameter} must use double quotes", diagnostic.GetMessage());
        Assert.Equal(parameter, TextAt(content, diagnostic));
        Assert.Equal(GherkinDiagnostics.StepParameterQuoteDiagnosticId, diagnostic.Id);
    }

    [Fact]
    public async Task Only_the_single_quoted_parameter_is_reported_when_another_uses_double_quotes()
    {
        const string content = """
            Feature: F

              Scenario: S
                Given The user 'Ada' has role "admin"
            """;

        var diagnostic = Assert.Single(await AnalyzeAsync(content));

        Assert.Equal("'Ada'", TextAt(content, diagnostic));
    }

    [Fact]
    public async Task Every_single_quoted_string_parameter_is_reported()
    {
        const string content = """
            Feature: F

              Scenario: S
                Given The user 'Ada' has role 'admin'
            """;

        var diagnostics = await AnalyzeAsync(content);

        Assert.Equal(2, diagnostics.Length);
        Assert.Equal("'Ada'", TextAt(content, diagnostics[0]));
        Assert.Equal("'admin'", TextAt(content, diagnostics[1]));
    }

    [Fact]
    public async Task An_apostrophe_inside_a_step_is_not_a_string_parameter()
    {
        const string content = """
            Feature: F

              Scenario: S
                Given The user's name is "Ada"
                And The user's account is open
            """;

        Assert.Empty(await AnalyzeAsync(content));
    }

    [Fact]
    public async Task An_apostrophe_in_the_step_text_does_not_hide_a_single_quoted_parameter()
    {
        const string content = """
            Feature: F

              Scenario: S
                Given The user's name is 'Ada'
            """;

        var diagnostic = Assert.Single(await AnalyzeAsync(content));

        Assert.Equal("'Ada'", TextAt(content, diagnostic));
    }

    [Fact]
    public async Task Int_and_word_parameters_are_not_quoted_string_parameters()
    {
        const string content = """
            Feature: F

              Scenario: S
                When The count is 5
                Given The user Ada exists
            """;

        Assert.Empty(await AnalyzeAsync(content));
    }

    [Fact]
    public async Task A_url_slash_stays_literal_and_the_string_parameter_still_uses_double_quotes()
    {
        const string content = """
            Feature: F

              Scenario: S
                Given The url is http://example.com/'Ada'
            """;

        var diagnostic = Assert.Single(await AnalyzeAsync(content));

        Assert.Equal("'Ada'", TextAt(content, diagnostic));
    }

    [Fact]
    public async Task Alternative_and_optional_text_still_require_double_quotes()
    {
        const string accepted = """
            Feature: F

              Scenario: S
                Given The user has an "apple"
                And The user has a "pear"
                And The user has "water"
                And The user has an "glass"
            """;
        Assert.Empty(await AnalyzeAsync(accepted));

        var diagnostic = Assert.Single(await AnalyzeAsync("Feature: F\n\n  Scenario: S\n    Given The user has an 'apple'\n"));
        Assert.Equal("'apple'", TextAt("Feature: F\n\n  Scenario: S\n    Given The user has an 'apple'\n", diagnostic));
    }

    [Fact]
    public async Task A_regex_string_parameter_must_use_double_quotes()
    {
        Assert.Empty(await AnalyzeAsync("Feature: F\n\n  Scenario: S\n    Then the message is \"hello\"\n"));

        var diagnostic = Assert.Single(await AnalyzeAsync("Feature: F\n\n  Scenario: S\n    Then the note is 'hello'\n"));
        Assert.Equal("'hello'", TextAt("Feature: F\n\n  Scenario: S\n    Then the note is 'hello'\n", diagnostic));
    }

    [Fact]
    public async Task A_step_definition_attribute_is_included()
    {
        var diagnostic = Assert.Single(await AnalyzeAsync("Feature: F\n\n  Scenario: S\n    Given The label is 'Name'\n"));

        Assert.Equal("'Name'", TextAt("Feature: F\n\n  Scenario: S\n    Given The label is 'Name'\n", diagnostic));
    }

    [Fact]
    public async Task Single_quotes_are_ignored_when_no_step_accepts_them_as_a_parameter()
    {
        const string content = """
            Feature: F

              Scenario: S
                Given The user is 'known'
            """;

        Assert.Empty(await AnalyzeAsync(content));
    }

    [Fact]
    public async Task Single_quotes_are_ignored_when_the_project_has_no_step_definitions()
    {
        const string content = """
            Feature: F

              Scenario: S
                Given The user 'Ada' signs in
            """;

        Assert.Empty(await AnalyzeAsync(content, steps: "public class Steps {}"));
    }

    [Fact]
    public async Task A_more_specific_step_wins_over_a_pattern_that_would_capture_an_apostrophe()
    {
        const string steps = """
            public class Steps
            {
                [Given("The user's name is {string}")]
                public void GivenName(string name) {}

                [Given("'(.*)'")]
                public void GivenQuoted(string value) {}
            }
            """;
        const string content = """
            Feature: F

              Scenario: S
                Given The user's name is 'Ada'
            """;

        var diagnostic = Assert.Single(await AnalyzeAsync(content, steps));

        Assert.Equal("'Ada'", TextAt(content, diagnostic));
    }

    [Fact]
    public async Task A_scenario_outline_placeholder_uses_double_quotes()
    {
        const string content = """
            Feature: F

              Scenario Outline: S
                Given The user '<name>' signs in

                Examples:
                  | name |
                  | Ada  |
            """;

        var diagnostic = Assert.Single(await AnalyzeAsync(content));

        Assert.Equal("'<name>'", TextAt(content, diagnostic));
    }

    [Fact]
    public async Task Background_and_a_scenario_under_a_rule_are_checked()
    {
        const string content = """
            Feature: F

              Background:
                Given The user 'Ada' signs in

              Rule: Access
                Scenario: S
                  Given The label is 'Name'
            """;

        var diagnostics = await AnalyzeAsync(content);

        Assert.Equal(new[] { "'Ada'", "'Name'" }, diagnostics.Select(diagnostic => TextAt(content, diagnostic)).ToArray());
    }

    [Fact]
    public async Task Doc_string_and_table_text_are_not_string_parameters()
    {
        const string content = """"
            Feature: F

              Scenario: S
                Given The user "Ada" signs in
                  """
                  'hello'
                  """
                And The user "Ada" has role "admin"
                  | 'role' |
                  | admin  |
            """";

        Assert.Empty(await AnalyzeAsync(content));
    }

    [Fact]
    public async Task An_unparseable_file_has_no_parameter_quote_diagnostic()
    {
        const string content = """
            Feature: F

              Scenario: S
                Given The user 'Ada' signs in
                given another
            """;

        Assert.Empty(await AnalyzeAsync(content));
    }

    [Fact]
    public async Task An_empty_string_parameter_must_use_double_quotes()
    {
        var diagnostic = Assert.Single(await AnalyzeAsync("Feature: F\n\n  Scenario: S\n    Given The user '' signs in\n"));

        Assert.Equal("''", TextAt("Feature: F\n\n  Scenario: S\n    Given The user '' signs in\n", diagnostic));
    }

    [Fact]
    public async Task An_escaped_single_quoted_parameter_is_one_value()
    {
        const string content = """
            Feature: F

              Scenario: S
                Given The user's name is 'it\'s'
            """;

        var diagnostic = Assert.Single(await AnalyzeAsync(content));

        Assert.Equal("'it\\'s'", TextAt(content, diagnostic));
    }

    [Fact]
    public async Task Numeric_parameters_and_custom_parameters_do_not_use_quotes()
    {
        const string steps = """
            public class Steps
            {
                [Given("The amount is {float}")]
                public void Amount(float amount) {}

                [Given("The total is {decimal}")]
                public void Total(decimal total) {}

                [Given("The price is {double}")]
                public void Price(double price) {}

                [Given("The big price is {bigdecimal}")]
                public void Big(decimal price) {}

                [When("The id is {long}")]
                public void Id(long id) {}

                [When("The code is {short}")]
                public void Code(short code) {}

                [When("The flag is {byte}")]
                public void Flag(byte flag) {}

                [Given("The user arrived on {date}")]
                public void Arrived(string date) {}
            }
            """;
        const string content = """
            Feature: F

              Scenario: S
                Given The amount is 1.5
                And The total is 2
                And The price is 3.25
                And The big price is 4.5
                When The id is 10
                And The code is 2
                And The flag is 1
                And The user arrived on Monday
            """;

        Assert.Empty(await AnalyzeAsync(content, steps));
    }

    [Fact]
    public async Task A_qualified_attribute_and_the_attribute_suffix_are_step_definitions()
    {
        const string steps = """
            public class Steps
            {
                [Reqnroll.Given("The user {string} signs in")]
                public void GivenUser(string name) {}

                [WhenAttribute("The count is {string}")]
                public void WhenCount(string count) {}
            }
            """;
        const string content = """
            Feature: F

              Scenario: S
                Given The user 'Ada' signs in
                When The count is '5'
            """;

        var diagnostics = await AnalyzeAsync(content, steps);

        Assert.Equal(new[] { "'Ada'", "'5'" }, diagnostics.Select(diagnostic => TextAt(content, diagnostic)).ToArray());
    }

    [Fact]
    public async Task An_attribute_without_an_expression_does_not_accept_a_string_parameter()
    {
        const string steps = """
            public class Steps
            {
                [Given]
                public void GivenTheUserIsKnown() {}

                [When("")]
                public void WhenEmpty() {}
            }
            """;

        Assert.Empty(await AnalyzeAsync("Feature: F\n\n  Scenario: S\n    Given The user 'Ada' signs in\n", steps));
    }

    [Fact]
    public async Task Escaped_braces_and_an_unclosed_parameter_are_literal_text()
    {
        const string steps = """
            public class Steps
            {
                [Given("The value is \\{string\\}")]
                public void GivenValue() {}

                [When("The user {string signs in")]
                public void WhenUser() {}
            }
            """;
        const string content = """
            Feature: F

              Scenario: S
                Given The value is {string}
                When The user {string signs in
            """;

        Assert.Empty(await AnalyzeAsync(content, steps));
    }

    [Fact]
    public async Task An_invalid_regular_expression_is_ignored()
    {
        const string steps = """
            public class Steps
            {
                [Given("^(")]
                public void GivenBroken() {}
            }
            """;

        Assert.Empty(await AnalyzeAsync("Feature: F\n\n  Scenario: S\n    Given The user 'Ada' signs in\n", steps));
    }

    [Fact]
    public async Task A_quoted_capture_can_follow_another_capture()
    {
        const string steps = """
            public class Steps
            {
                [Then(@"^user (.*) said '(.*)'$")]
                public void ThenSaid(string user, string message) {}
            }
            """;
        const string content = "Feature: F\n\n  Scenario: S\n    Then user Ada said 'hello'\n";
        var diagnostic = Assert.Single(await AnalyzeAsync(content, steps));

        Assert.Equal("'hello'", TextAt(content, diagnostic));
    }

    [Fact]
    public async Task A_regex_parameter_uses_the_quote_written_in_the_pattern()
    {
        const string steps = """
            public class Steps
            {
                [When(@"The count is \d+")]
                public void WhenCount() {}

                [Then(@"the note is '(.*)'$")]
                public void ThenNote(string note) {}
            }
            """;
        Assert.Empty(await AnalyzeAsync("Feature: F\n\n  Scenario: S\n    When The count is 5\n", steps));

        var diagnostic = Assert.Single(await AnalyzeAsync("Feature: F\n\n  Scenario: S\n    Then the note is 'hello'\n", steps));
        Assert.Equal("'hello'", TextAt("Feature: F\n\n  Scenario: S\n    Then the note is 'hello'\n", diagnostic));
    }

    [Fact]
    public async Task A_non_feature_file_is_ignored()
    {
        var diagnostics = await AnalyzeFilesAsync(Steps, ("Notes.txt", "Given The user 'Ada' signs in\n"));

        Assert.Empty(diagnostics);
    }

    [Fact]
    public async Task Only_the_feature_with_single_quotes_is_reported()
    {
        var diagnostics = await AnalyzeFilesAsync(
            Steps,
            ("Good.feature", "Feature: F\n\n  Scenario: S\n    Given The user \"Ada\" signs in\n"),
            ("Bad.feature", "Feature: F\n\n  Scenario: S\n    Given The user 'Ada' signs in\n"));
        var diagnostic = Assert.Single(diagnostics);

        Assert.Equal("Bad.feature", diagnostic.Location.GetLineSpan().Path);
    }

    private static string TextAt(string content, Diagnostic diagnostic)
    {
        var span = diagnostic.Location.SourceSpan;
        return content.Substring(span.Start, span.Length);
    }

    private static Task<ImmutableArray<Diagnostic>> AnalyzeAsync(string content, string? steps = null) =>
        AnalyzeFilesAsync(steps ?? Steps, ("Login.feature", content));

    private static async Task<ImmutableArray<Diagnostic>> AnalyzeFilesAsync(string steps, params (string Path, string Content)[] files)
    {
        var compilation = CSharpCompilation.Create(
            "StepParameterQuoteAnalyzerTests",
            [CSharpSyntaxTree.ParseText(steps)],
            options: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        var additional = files
            .Select(file => (AdditionalText)new InMemoryAdditionalText(file.Path, SourceText.From(file.Content, Encoding.UTF8)))
            .ToImmutableArray();
        var diagnostics = await compilation
            .WithAnalyzers(
                ImmutableArray.Create<DiagnosticAnalyzer>(new StepParameterQuoteAnalyzer()),
                new AnalyzerOptions(additional))
            .GetAnalyzerDiagnosticsAsync();
        return diagnostics
            .Where(diagnostic => diagnostic.Id == GherkinDiagnostics.StepParameterQuoteDiagnosticId)
            .ToImmutableArray();
    }
}
