using System.Collections.Immutable;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;

namespace Whatever.Gherkin.Analyzers.Tests;

public class KeywordCapitalizationAnalyzerTests
{
    [Fact]
    public async Task Canonical_keywords_are_accepted()
    {
        const string content = """
            Feature: Sign in

              Background:
                Given The user exists

              Scenario: A known user signs in
                When The user signs in
                Then The user is signed in
                And The session is stored
                But The user is not an admin

              Scenario Outline: attempts
                Given <count> attempts

                Examples:
                  | count |
                  | 1 |
            """;

        Assert.Empty(await AnalyzeAsync(content));
    }

    [Theory]
    [InlineData("given", "Given")]
    [InlineData("GIVEN", "Given")]
    [InlineData("when", "When")]
    [InlineData("THEN", "Then")]
    [InlineData("and", "And")]
    [InlineData("but", "But")]
    public async Task Step_keyword_must_use_gherkin_capitalization(string actual, string canonical)
    {
        var diagnostic = Assert.Single(await AnalyzeAsync("Feature: F\n\n  Scenario: S\n    " + actual + " The user\n"));

        Assert.Equal($"Keyword '{actual}' must be written as '{canonical}'", diagnostic.GetMessage());
        Assert.Equal(canonical, diagnostic.Properties[GherkinDiagnostics.KeywordProperty]);
        Assert.Equal(actual, TextAt("Feature: F\n\n  Scenario: S\n    " + actual + " The user\n", diagnostic));
    }

    [Theory]
    [InlineData("feature", "Feature")]
    [InlineData("scenario", "Scenario")]
    [InlineData("SCENARIO", "Scenario")]
    [InlineData("background", "Background")]
    [InlineData("examples", "Examples")]
    [InlineData("scenario outline", "Scenario Outline")]
    public async Task Structural_keyword_must_use_gherkin_capitalization(string actual, string canonical)
    {
        var content = actual + ": Sign in\n";
        var diagnostic = Assert.Single(await AnalyzeAsync(content));

        Assert.Equal($"Keyword '{actual}' must be written as '{canonical}'", diagnostic.GetMessage());
    }

    [Fact]
    public async Task Localized_keyword_uses_that_language()
    {
        const string content = """
            # language: de
            Funktionalität: Anmeldung

              Szenario: Erfolg
                angenommen Der Benutzer existiert
            """;

        var diagnostic = Assert.Single(await AnalyzeAsync(content));

        Assert.Equal("Keyword 'angenommen' must be written as 'Angenommen'", diagnostic.GetMessage());
    }

    [Fact]
    public async Task Multi_word_keyword_is_matched_as_a_whole()
    {
        const string content = """
            # language: de
            Funktionalität: Konten

              Szenario: Zwei
                gegeben seien zwei Konten
            """;

        var diagnostic = Assert.Single(await AnalyzeAsync(content));

        Assert.Equal("Keyword 'gegeben seien' must be written as 'Gegeben seien'", diagnostic.GetMessage());
    }

    [Fact]
    public async Task Comment_doc_string_and_table_are_not_keywords()
    {
        const string content = """"
            Feature: F

              Scenario: S
                Given A document:
                  """
                  given this stays inside the document
                  """
                And A table:
                  | given |
                # given this is a comment
            """";

        Assert.Empty(await AnalyzeAsync(content));
    }

    [Fact]
    public async Task Keyword_after_a_step_is_reported_when_the_file_cannot_be_parsed()
    {
        const string content = """
            Feature: F

              Scenario: S
                Given The user
                given another
            """;

        var diagnostic = Assert.Single(await AnalyzeAsync(content));

        Assert.Equal("Keyword 'given' must be written as 'Given'", diagnostic.GetMessage());
    }

    [Fact]
    public async Task A_keyword_followed_by_a_letter_is_ordinary_text()
    {
        Assert.Empty(await AnalyzeAsync("Feature: F\n\n  Scenario: S\n    GivenThe user is known\n"));
    }

    [Fact]
    public async Task An_unknown_language_uses_the_default_keywords()
    {
        const string content = """
            # language: zz
            Feature: F

              Scenario: S
                given The user is known
            """;

        var diagnostic = Assert.Single(await AnalyzeAsync(content));

        Assert.Equal("Keyword 'given' must be written as 'Given'", diagnostic.GetMessage());
    }

    [Fact]
    public async Task A_blank_language_comment_uses_the_default_keywords()
    {
        const string content = """

            # language:
            Feature: F

              Scenario: S
                given The user is known
            """;

        var diagnostic = Assert.Single(await AnalyzeAsync(content));

        Assert.Equal("Keyword 'given' must be written as 'Given'", diagnostic.GetMessage());
    }

    [Fact]
    public async Task A_language_comment_after_blank_lines_is_used()
    {
        const string content = """

            # language: de
            Funktionalität: Anmeldung

              Szenario: Erfolg
                angenommen Der Benutzer existiert
            """;

        var diagnostic = Assert.Single(await AnalyzeAsync(content));

        Assert.Equal("Keyword 'angenommen' must be written as 'Angenommen'", diagnostic.GetMessage());
    }

    [Fact]
    public async Task A_backtick_doc_string_is_not_scanned_for_keywords()
    {
        const string content = """
            Feature: F

              Scenario: S
                Given A document:
                  ```
                  given this stays inside the document
                  ```
            """;

        Assert.Empty(await AnalyzeAsync(content));
    }

    [Fact]
    public async Task An_empty_feature_file_has_no_keyword_diagnostic()
    {
        Assert.Empty(await AnalyzeAsync(string.Empty));
    }

    [Fact]
    public async Task Non_feature_file_is_ignored()
    {
        Assert.Empty(await AnalyzeAsync(("Notes.txt", "given The user\n")));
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
            "KeywordCapitalizationAnalyzerTests",
            [CSharpSyntaxTree.ParseText(string.Empty)],
            options: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        var additionalFiles = files
            .Select(file => (AdditionalText)new InMemoryAdditionalText(file.Path, SourceText.From(file.Content, Encoding.UTF8)))
            .ToImmutableArray();
        var diagnostics = await compilation
            .WithAnalyzers(
                ImmutableArray.Create<DiagnosticAnalyzer>(new KeywordCapitalizationAnalyzer()),
                new AnalyzerOptions(additionalFiles))
            .GetAnalyzerDiagnosticsAsync();
        return diagnostics
            .Where(diagnostic => diagnostic.Id == GherkinDiagnostics.KeywordCapitalizationDiagnosticId)
            .ToImmutableArray();
    }
}
