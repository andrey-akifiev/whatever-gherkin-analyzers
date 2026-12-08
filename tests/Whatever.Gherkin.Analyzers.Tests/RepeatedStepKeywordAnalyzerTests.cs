using System.Collections.Immutable;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;

namespace Whatever.Gherkin.Analyzers.Tests;

public class RepeatedStepKeywordAnalyzerTests
{
    [Fact]
    public async Task One_Given_When_and_Then_with_repeated_And_and_But_is_accepted()
    {
        const string content = """
            Feature: F

              Scenario: S
                Given The user is known
                And The account exists
                But The account is locked
                When The user signs in
                And The password is checked
                Then The user is signed in
                And The session is stored
                But The user is not an admin
            """;

        Assert.Empty(await AnalyzeAsync(content));
    }

    [Theory]
    [InlineData("Given", "The account exists")]
    [InlineData("When", "The password is checked")]
    [InlineData("Then", "The session is stored")]
    public async Task A_second_primary_keyword_is_reported(string keyword, string text)
    {
        var content = $"""
            Feature: F

              Scenario: S
                Given The user is known
                When The user signs in
                Then The user is signed in
                {keyword} {text}
            """;

        var diagnostic = Assert.Single(await AnalyzeAsync(content));

        Assert.Equal($"Keyword '{keyword}' can be used only once in a scenario", diagnostic.GetMessage());
        Assert.Equal("And", diagnostic.Properties[GherkinDiagnostics.KeywordProperty]);
        Assert.Equal(keyword, TextAt(content, diagnostic));
    }

    [Fact]
    public async Task And_between_two_Given_steps_does_not_reset_the_count()
    {
        const string content = """
            Feature: F

              Scenario: S
                Given The user is known
                And The account exists
                Given The account is locked
            """;

        var diagnostic = Assert.Single(await AnalyzeAsync(content));

        Assert.Equal("Given", TextAt(content, diagnostic));
    }

    [Fact]
    public async Task Every_extra_Given_is_reported()
    {
        const string content = """
            Feature: F

              Scenario: S
                Given The user is known
                Given The account exists
                Given The account is locked
            """;

        Assert.Equal(2, (await AnalyzeAsync(content)).Length);
    }

    [Fact]
    public async Task Each_scenario_can_use_Given_once()
    {
        const string content = """
            Feature: F

              Scenario: First
                Given The user is known
                When The user signs in

              Scenario: Second
                Given The account exists
                When The user signs out
            """;

        Assert.Empty(await AnalyzeAsync(content));
    }

    [Fact]
    public async Task Background_may_repeat_Given()
    {
        const string content = """
            Feature: F

              Background:
                Given The user exists
                Given The account exists

              Scenario: S
                When The user signs in
            """;

        Assert.Empty(await AnalyzeAsync(content));
    }

    [Fact]
    public async Task Scenario_Outline_is_checked()
    {
        const string content = """
            Feature: F

              Scenario Outline: add
                Given <a>
                When The numbers are added
                When The result is read

                Examples:
                  | a |
                  | 1 |
            """;

        var diagnostic = Assert.Single(await AnalyzeAsync(content));

        Assert.Equal("Keyword 'When' can be used only once in a scenario", diagnostic.GetMessage());
    }

    [Fact]
    public async Task Scenario_under_a_rule_is_checked()
    {
        const string content = """
            Feature: F

              Rule: Signing in

                Scenario: S
                  Given The user is known
                  Given The account exists
            """;

        Assert.Single(await AnalyzeAsync(content));
    }

    [Fact]
    public async Task A_second_Given_synonym_is_the_same_keyword()
    {
        const string content = """
            # language: de
            Funktionalität: Konten

              Szenario: Zwei
                Angenommen Der Benutzer existiert
                Gegeben sei ein Konto
            """;

        var diagnostic = Assert.Single(await AnalyzeAsync(content));

        Assert.Equal("Keyword 'Gegeben sei' can be used only once in a scenario", diagnostic.GetMessage());
        Assert.Equal("Und", diagnostic.Properties[GherkinDiagnostics.KeywordProperty]);
    }

    [Fact]
    public async Task A_bullet_step_can_be_repeated()
    {
        const string content = """
            Feature: F

              Scenario: S
                * The account is open
                * The account stays open
            """;

        Assert.Empty(await AnalyzeAsync(content));
    }

    [Fact]
    public async Task Unparseable_file_has_no_diagnostic()
    {
        Assert.Empty(await AnalyzeAsync("this is not gherkin\n"));
    }

    [Fact]
    public async Task Non_feature_file_is_ignored()
    {
        Assert.Empty(await AnalyzeAsync(("Notes.txt", "Given One\nGiven Two\n")));
    }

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
            "RepeatedStepKeywordAnalyzerTests",
            [CSharpSyntaxTree.ParseText(string.Empty)],
            options: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        var additionalFiles = files
            .Select(file => (AdditionalText)new InMemoryAdditionalText(file.Path, SourceText.From(file.Content, Encoding.UTF8)))
            .ToImmutableArray();
        var diagnostics = await compilation
            .WithAnalyzers(
                ImmutableArray.Create<DiagnosticAnalyzer>(new RepeatedStepKeywordAnalyzer()),
                new AnalyzerOptions(additionalFiles))
            .GetAnalyzerDiagnosticsAsync();
        return diagnostics
            .Where(diagnostic => diagnostic.Id == GherkinDiagnostics.RepeatedStepKeywordDiagnosticId)
            .ToImmutableArray();
    }
}
