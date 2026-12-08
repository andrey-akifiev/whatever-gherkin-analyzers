using System.Collections.Immutable;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;

namespace Whatever.Gherkin.Analyzers.Tests;

public class ThenAfterWhenAnalyzerTests
{
    [Fact]
    public async Task When_followed_by_And_is_accepted()
    {
        const string content = """
            Feature: F

              Scenario: S
                Given The user is known
                When The user signs in
                And The session is stored
            """;

        Assert.Empty(await AnalyzeAsync(content));
    }

    [Fact]
    public async Task Given_When_Then_is_accepted()
    {
        const string content = """
            Feature: F

              Scenario: S
                Given The user is known
                When The user signs in
                Then The user is signed in
            """;

        Assert.Empty(await AnalyzeAsync(content));
    }

    [Fact]
    public async Task When_after_Then_is_reported()
    {
        const string content = """
            Feature: F

              Scenario: S
                Given The user is known
                Then The user is signed in
                When The user signs in
            """;

        var diagnostic = Assert.Single(await AnalyzeAsync(content));

        Assert.Equal("When step 'The user signs in' must not come after a Then step", diagnostic.GetMessage());
        Assert.Equal("And", diagnostic.Properties[GherkinDiagnostics.KeywordProperty]);
        Assert.Equal("When", TextAt(content, diagnostic));
    }

    [Fact]
    public async Task And_after_Then_is_not_reported()
    {
        const string content = """
            Feature: F

              Scenario: S
                When The user signs in
                Then The user is signed in
                And The session is stored
            """;

        Assert.Empty(await AnalyzeAsync(content));
    }

    [Fact]
    public async Task Every_When_after_Then_is_reported()
    {
        const string content = """
            Feature: F

              Scenario: S
                Then The user is signed in
                When The user signs in
                When The user signs out
            """;

        var diagnostics = await AnalyzeAsync(content);

        Assert.Equal(2, diagnostics.Length);
        Assert.All(diagnostics, diagnostic => Assert.Contains("must not come after a Then step", diagnostic.GetMessage()));
    }

    [Fact]
    public async Task When_after_Then_is_reported_when_Given_comes_between_them()
    {
        const string content = """
            Feature: F

              Scenario: S
                Then The user is signed in
                Given The account exists
                When The user signs in
            """;

        Assert.Single(await AnalyzeAsync(content));
    }

    [Fact]
    public async Task Scenarios_are_checked_separately()
    {
        const string content = """
            Feature: F

              Scenario: First
                When The user signs in
                And The session is stored

              Scenario: Second
                Given The user is known
                Then The user is signed in
            """;

        Assert.Empty(await AnalyzeAsync(content));
    }

    [Fact]
    public async Task Background_When_after_Then_does_not_apply_to_the_scenario()
    {
        const string content = """
            Feature: F

              Background:
                Then The system is up
                When The system starts

              Scenario: S
                Given The user is known
                When The user signs in
                Then The user is signed in
            """;

        var diagnostic = Assert.Single(await AnalyzeAsync(content));

        Assert.Equal("When step 'The system starts' must not come after a Then step", diagnostic.GetMessage());
    }

    [Fact]
    public async Task Scenario_under_a_rule_is_checked()
    {
        const string content = """
            Feature: F

              Rule: Signing in

                Scenario: S
                  Then The user is signed in
                  When The user signs in
            """;

        Assert.Single(await AnalyzeAsync(content));
    }

    [Fact]
    public async Task Localized_Then_after_When_uses_the_language_And_keyword()
    {
        const string content = """
            # language: de
            Funktionalität: Anmeldung

              Szenario: Erfolg
                Dann Der Benutzer ist angemeldet
                Wenn Der Benutzer sich anmeldet
            """;

        var diagnostic = Assert.Single(await AnalyzeAsync(content));

        Assert.Equal("When step 'Der Benutzer sich anmeldet' must not come after a Then step", diagnostic.GetMessage());
        Assert.Equal("Und", diagnostic.Properties[GherkinDiagnostics.KeywordProperty]);
        Assert.Equal("Wenn", TextAt(content, diagnostic));
    }

    [Fact]
    public async Task But_and_a_bullet_after_Then_are_accepted()
    {
        const string content = """
            Feature: F

              Scenario: S
                Given The user is known
                When The user signs in
                Then The user is signed in
                But The user is not an admin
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
        var diagnostics = await AnalyzeAsync(("Notes.txt", "When The user signs in\nThen The user is signed in\n"));

        Assert.Empty(diagnostics);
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
            "ThenAfterWhenAnalyzerTests",
            [CSharpSyntaxTree.ParseText(string.Empty)],
            options: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        var additionalFiles = files
            .Select(file => (AdditionalText)new InMemoryAdditionalText(file.Path, SourceText.From(file.Content, Encoding.UTF8)))
            .ToImmutableArray();
        var diagnostics = await compilation
            .WithAnalyzers(ImmutableArray.Create<DiagnosticAnalyzer>(new WhenAfterThenAnalyzer()), new AnalyzerOptions(additionalFiles))
            .GetAnalyzerDiagnosticsAsync();
        return diagnostics
            .Where(diagnostic => diagnostic.Id == GherkinDiagnostics.WhenAfterThenDiagnosticId)
            .ToImmutableArray();
    }
}
