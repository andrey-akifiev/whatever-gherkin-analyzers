using System.Collections.Immutable;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;

namespace Whatever.Gherkin.Analyzers.Tests;

public class StepTextCapitalizationAnalyzerTests
{
    [Fact]
    public async Task Step_text_that_starts_with_a_capital_letter_is_accepted()
    {
        const string content = """
            Feature: F

              Background:
                Given The user exists

              Scenario: S
                When The user signs in
                Then The user is signed in
                And The session is stored
                But The user is not an admin
                * The account is open
            """;

        Assert.Empty(await AnalyzeAsync(content));
    }

    [Theory]
    [InlineData("Given", "the user is known")]
    [InlineData("When", "the user signs in")]
    [InlineData("Then", "the user is signed in")]
    [InlineData("And", "the session is stored")]
    [InlineData("But", "the user is not an admin")]
    [InlineData("*", "the account is open")]
    public async Task Step_text_must_start_with_a_capital_letter(string keyword, string text)
    {
        var content = "Feature: F\n\n  Scenario: S\n    " + keyword + " " + text + "\n";
        var diagnostic = Assert.Single(await AnalyzeAsync(content));

        Assert.Equal($"Step text '{text}' must start with a capital letter", diagnostic.GetMessage());
        Assert.Equal(text[0].ToString(), TextAt(content, diagnostic));
    }

    [Theory]
    [InlineData("2 users exist")]
    [InlineData("<count> users exist")]
    [InlineData("\"hello\" is shown")]
    public async Task Step_text_that_does_not_start_with_a_letter_is_accepted(string text)
    {
        Assert.Empty(await AnalyzeAsync("Feature: F\n\n  Scenario: S\n    Given " + text + "\n"));
    }

    [Fact]
    public async Task Localized_step_text_must_start_with_a_capital_letter()
    {
        const string content = """
            # language: de
            Funktionalität: Anmeldung

              Szenario: Erfolg
                Angenommen der Benutzer existiert
            """;

        var diagnostic = Assert.Single(await AnalyzeAsync(content));

        Assert.Equal("Step text 'der Benutzer existiert' must start with a capital letter", diagnostic.GetMessage());
    }

    [Fact]
    public async Task Unparseable_file_has_no_step_text_diagnostic()
    {
        const string content = """
            Feature: F

              Scenario: S
                Given The user
                given another
            """;

        Assert.Empty(await AnalyzeAsync(content));
    }

    [Fact]
    public async Task A_step_under_a_rule_must_start_with_a_capital_letter()
    {
        const string content = """
            Feature: F

              Rule: Access
                Scenario: S
                  Given the user is known
            """;

        var diagnostic = Assert.Single(await AnalyzeAsync(content));

        Assert.Equal("t", TextAt(content, diagnostic));
    }

    [Fact]
    public async Task A_non_feature_file_is_ignored()
    {
        Assert.Empty(await AnalyzeAsync("Given the user is known\n", "Notes.txt"));
    }

    private static string TextAt(string content, Diagnostic diagnostic)
    {
        var span = diagnostic.Location.SourceSpan;
        return content.Substring(span.Start, span.Length);
    }

    private static Task<ImmutableArray<Diagnostic>> AnalyzeAsync(string content) =>
        AnalyzeAsync(content, "Login.feature");

    private static async Task<ImmutableArray<Diagnostic>> AnalyzeAsync(string content, string path)
    {
        var compilation = CSharpCompilation.Create(
            "StepTextCapitalizationAnalyzerTests",
            [CSharpSyntaxTree.ParseText(string.Empty)],
            options: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        var diagnostics = await compilation
            .WithAnalyzers(
                ImmutableArray.Create<DiagnosticAnalyzer>(new StepTextCapitalizationAnalyzer()),
                new AnalyzerOptions(ImmutableArray.Create<AdditionalText>(
                    new InMemoryAdditionalText(path, SourceText.From(content, Encoding.UTF8)))))
            .GetAnalyzerDiagnosticsAsync();
        return diagnostics
            .Where(diagnostic => diagnostic.Id == GherkinDiagnostics.StepTextCapitalizationDiagnosticId)
            .ToImmutableArray();
    }
}
