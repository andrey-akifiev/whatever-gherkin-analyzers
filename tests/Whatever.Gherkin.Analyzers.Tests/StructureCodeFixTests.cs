using Whatever.Gherkin.Analyzers.CodeFixes;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Whatever.Gherkin.Analyzers.Tests;

public class EmptyScenarioCodeFixTests
{
    [Fact]
    public async Task Code_fix_inserts_a_Given_step_after_the_scenario()
    {
        const string content = """
            Feature: F

              Scenario: Sign in
            """;

        var action = Assert.Single(await AnalyzerProbe.GetActionsAsync(content, Analyzer, Provider));
        Assert.Equal("Insert a 'Given' step", action.Title);

        var fixedContent = Normalize(await AnalyzerProbe.ApplyAllAsync(content, Analyzer, Provider));

        Assert.Contains("  Scenario: Sign in\n    Given ", fixedContent);
        Assert.Empty(await AnalyzerProbe.AnalyzeAsync(Analyzer, GherkinDiagnostics.EmptyScenarioDiagnosticId, fixedContent));
    }

    [Fact]
    public async Task Code_fix_inserts_the_step_after_the_description()
    {
        const string content = """
            Feature: F

              Scenario: Sign in
                The user has an account
            """;

        var fixedContent = Normalize(await AnalyzerProbe.ApplyAllAsync(content, Analyzer, Provider));

        Assert.Contains("    The user has an account\n    Given ", fixedContent);
        Assert.Empty(await AnalyzerProbe.AnalyzeAsync(Analyzer, GherkinDiagnostics.EmptyScenarioDiagnosticId, fixedContent));
    }

    [Fact]
    public async Task A_scenario_with_a_step_offers_no_fix()
    {
        const string content = """
            Feature: F

              Scenario: Sign in
                Given The user exists
            """;

        Assert.Empty(await AnalyzerProbe.GetActionsAsync(content, Analyzer, Provider));
    }

    private static DiagnosticAnalyzer Analyzer => new EmptyScenarioAnalyzer();

    private static CodeFixProvider Provider => new EmptyScenarioCodeFixProvider();

    private static string Normalize(string content) => content.Replace("\r\n", "\n");
}

public class FirstStepKeywordCodeFixTests
{
    [Fact]
    public async Task Code_fix_replaces_the_opening_And_with_Given()
    {
        const string content = """
            Feature: F

              Scenario: S
                And The user exists
                But The account is locked
            """;

        var fixedContent = Normalize(await AnalyzerProbe.ApplyAllAsync(content, Analyzer, Provider));

        Assert.Contains("    Given The user exists\n", fixedContent);
        Assert.Contains("    But The account is locked", fixedContent);
        Assert.Empty(await AnalyzerProbe.AnalyzeAsync(Analyzer, GherkinDiagnostics.FirstStepKeywordDiagnosticId, fixedContent));
    }

    [Fact]
    public async Task Code_fix_uses_the_language_Given_keyword()
    {
        const string content = """
            # language: de
            Funktionalität: F

              Szenario: S
                Und Der Benutzer existiert
            """;

        var fixedContent = Normalize(await AnalyzerProbe.ApplyAllAsync(content, Analyzer, Provider));

        Assert.Contains("Angenommen Der Benutzer existiert", fixedContent);
    }

    private static DiagnosticAnalyzer Analyzer => new FirstStepKeywordAnalyzer();

    private static CodeFixProvider Provider => new GivenKeywordCodeFixProvider();

    private static string Normalize(string content) => content.Replace("\r\n", "\n");
}

public class DuplicateTagCodeFixTests
{
    [Fact]
    public async Task Code_fix_removes_a_duplicate_tag_on_the_same_line()
    {
        const string content = """
            Feature: F

              @slow @fast @slow
              Scenario: S
                Given The user exists
            """;

        var fixedContent = Normalize(await AnalyzerProbe.ApplyAllAsync(content, Analyzer, Provider));

        Assert.Contains("  @slow @fast\n", fixedContent);
        Assert.DoesNotContain("@slow @fast @slow", fixedContent);
        Assert.Empty(await AnalyzerProbe.AnalyzeAsync(Analyzer, GherkinDiagnostics.DuplicateTagDiagnosticId, fixedContent));
    }

    [Fact]
    public async Task Code_fix_removes_a_duplicate_tag_line()
    {
        const string content = """
            @a
            @a
            Feature: F

              Scenario: S
                Given The user exists
            """;

        var fixedContent = Normalize(await AnalyzerProbe.ApplyAllAsync(content, Analyzer, Provider));

        Assert.Contains("@a\nFeature: F\n", fixedContent);
        Assert.Empty(await AnalyzerProbe.AnalyzeAsync(Analyzer, GherkinDiagnostics.DuplicateTagDiagnosticId, fixedContent));
    }

    private static DiagnosticAnalyzer Analyzer => new DuplicateTagAnalyzer();

    private static CodeFixProvider Provider => new DuplicateTagCodeFixProvider();

    private static string Normalize(string content) => content.Replace("\r\n", "\n");
}

public class BackgroundStepCodeFixTests
{
    [Fact]
    public async Task Code_fix_replaces_When_and_Then_with_Given()
    {
        const string content = """
            Feature: F

              Background:
                When The user signs in
                Then The user is signed in

              Scenario: S
                Given The user exists
            """;

        var fixedContent = Normalize(await AnalyzerProbe.ApplyAllAsync(content, Analyzer, Provider));

        Assert.Contains("    Given The user signs in\n", fixedContent);
        Assert.Contains("    Given The user is signed in\n", fixedContent);
        Assert.Empty(await AnalyzerProbe.AnalyzeAsync(Analyzer, GherkinDiagnostics.BackgroundStepDiagnosticId, fixedContent));
    }

    private static DiagnosticAnalyzer Analyzer => new BackgroundStepAnalyzer();

    private static CodeFixProvider Provider => new GivenKeywordCodeFixProvider();

    private static string Normalize(string content) => content.Replace("\r\n", "\n");
}
