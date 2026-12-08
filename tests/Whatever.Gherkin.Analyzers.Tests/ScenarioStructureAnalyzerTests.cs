using Microsoft.CodeAnalysis;

namespace Whatever.Gherkin.Analyzers.Tests;

public class EmptyScenarioAnalyzerTests
{
    [Fact]
    public async Task A_scenario_with_a_step_is_accepted()
    {
        const string content = """
            Feature: F

              Scenario: Sign in
                Given The user exists
            """;

        Assert.Empty(await AnalyzeAsync(content));
    }

    [Fact]
    public async Task An_empty_scenario_is_reported()
    {
        const string content = """
            Feature: F

              Scenario: Sign in
            """;

        var diagnostic = Assert.Single(await AnalyzeAsync(content));

        Assert.Equal("Scenario 'Sign in' must contain a step", diagnostic.GetMessage());
        Assert.Equal("Given", diagnostic.Properties[GherkinDiagnostics.KeywordProperty]);
        Assert.Equal("Sign in", TextAt(content, diagnostic));
    }

    [Fact]
    public async Task An_empty_scenario_outline_and_a_scenario_under_a_rule_are_reported()
    {
        const string content = """
            Feature: F

              Scenario Outline: Missing

              Rule: Access
                Scenario: Nested
            """;

        var diagnostics = await AnalyzeAsync(content);

        Assert.Equal(
            new[] { "Scenario 'Missing' must contain a step", "Scenario 'Nested' must contain a step" },
            diagnostics.Select(diagnostic => diagnostic.GetMessage()).ToArray());
    }

    [Fact]
    public async Task An_unparseable_file_has_no_empty_scenario_diagnostic()
    {
        Assert.Empty(await AnalyzeAsync("this is not gherkin\n"));
    }

    private static string TextAt(string content, Diagnostic diagnostic)
    {
        var span = diagnostic.Location.SourceSpan;
        return content.Substring(span.Start, span.Length);
    }

    private static Task<IReadOnlyList<Diagnostic>> AnalyzeAsync(string content) =>
        Cast(AnalyzerProbe.AnalyzeAsync(new EmptyScenarioAnalyzer(), GherkinDiagnostics.EmptyScenarioDiagnosticId, content));

    private static async Task<IReadOnlyList<Diagnostic>> Cast(Task<System.Collections.Immutable.ImmutableArray<Diagnostic>> diagnostics) =>
        await diagnostics;
}

public class FirstStepKeywordAnalyzerTests
{
    [Theory]
    [InlineData("Given")]
    [InlineData("When")]
    [InlineData("Then")]
    [InlineData("*")]
    public async Task A_primary_first_step_is_accepted(string keyword)
    {
        var content = "Feature: F\n\n  Scenario: S\n    " + keyword + " The user exists\n    And The account exists\n";

        Assert.Empty(await AnalyzeAsync(content));
    }

    [Theory]
    [InlineData("And")]
    [InlineData("But")]
    public async Task And_or_But_cannot_open_a_scenario(string keyword)
    {
        var content = "Feature: F\n\n  Scenario: S\n    " + keyword + " The user exists\n";
        var diagnostic = Assert.Single(await AnalyzeAsync(content));

        Assert.Equal($"Keyword '{keyword}' cannot be the first step in a scenario", diagnostic.GetMessage());
        Assert.Equal("Given", diagnostic.Properties[GherkinDiagnostics.KeywordProperty]);
        Assert.Equal(keyword, TextAt(content, diagnostic));
    }

    [Fact]
    public async Task And_cannot_open_a_background()
    {
        const string content = """
            Feature: F

              Background:
                And The user exists

              Scenario: S
                Given The user signs in
            """;

        var diagnostic = Assert.Single(await AnalyzeAsync(content));

        Assert.Equal("Keyword 'And' cannot be the first step in a background", diagnostic.GetMessage());
    }

    [Fact]
    public async Task A_localized_opening_keyword_is_replaced_with_Given()
    {
        const string content = """
            # language: de
            Funktionalität: F

              Szenario: S
                Und Der Benutzer existiert
            """;

        var diagnostic = Assert.Single(await AnalyzeAsync(content));

        Assert.Equal("Keyword 'Und' cannot be the first step in a scenario", diagnostic.GetMessage());
        Assert.Equal("Angenommen", diagnostic.Properties[GherkinDiagnostics.KeywordProperty]);
    }

    [Fact]
    public async Task A_scenario_under_a_rule_is_checked()
    {
        const string content = """
            Feature: F

              Rule: Access
                Scenario: S
                  But The user exists
            """;

        Assert.Single(await AnalyzeAsync(content));
    }

    private static string TextAt(string content, Diagnostic diagnostic)
    {
        var span = diagnostic.Location.SourceSpan;
        return content.Substring(span.Start, span.Length);
    }

    private static Task<System.Collections.Immutable.ImmutableArray<Diagnostic>> AnalyzeAsync(string content) =>
        AnalyzerProbe.AnalyzeAsync(new FirstStepKeywordAnalyzer(), GherkinDiagnostics.FirstStepKeywordDiagnosticId, content);
}

public class DuplicateScenarioNameAnalyzerTests
{
    [Fact]
    public async Task Distinct_scenario_names_are_accepted()
    {
        const string content = """
            Feature: F

              Scenario: Sign in
                Given The user exists

              Scenario Outline: Sign out
                Given The user leaves
            """;

        Assert.Empty(await AnalyzeAsync(content));
    }

    [Fact]
    public async Task Names_that_differ_by_case_are_distinct()
    {
        const string content = """
            Feature: F

              Scenario: Sign in
                Given The user exists

              Scenario: sign in
                Given The user leaves
            """;

        Assert.Empty(await AnalyzeAsync(content));
    }

    [Fact]
    public async Task A_repeated_name_in_the_same_feature_is_reported()
    {
        const string content = """
            Feature: F

              Scenario: Sign in
                Given The user exists

              Rule: Again
                Scenario Outline: Sign in
                  Given The user returns
            """;

        var diagnostic = Assert.Single(await AnalyzeAsync(content));

        Assert.Equal("Scenario name 'Sign in' is already used", diagnostic.GetMessage());
        Assert.Equal(6, diagnostic.Location.GetLineSpan().StartLinePosition.Line);
    }

    [Fact]
    public async Task A_repeated_name_in_another_feature_file_is_reported()
    {
        var diagnostics = await AnalyzerProbe.AnalyzeAsync(
            new DuplicateScenarioNameAnalyzer(),
            GherkinDiagnostics.DuplicateScenarioNameDiagnosticId,
            ("Alpha.feature", "Feature: A\n\n  Scenario: Sign in\n    Given The user exists\n"),
            ("Beta.feature", "Feature: B\n\n  Scenario: Sign in\n    Given The user exists\n"));
        var diagnostic = Assert.Single(diagnostics);

        Assert.Equal("Beta.feature", diagnostic.Location.GetLineSpan().Path);
        Assert.Equal("Scenario name 'Sign in' is already used", diagnostic.GetMessage());
    }

    private static Task<System.Collections.Immutable.ImmutableArray<Diagnostic>> AnalyzeAsync(string content) =>
        AnalyzerProbe.AnalyzeAsync(new DuplicateScenarioNameAnalyzer(), GherkinDiagnostics.DuplicateScenarioNameDiagnosticId, content);
}
