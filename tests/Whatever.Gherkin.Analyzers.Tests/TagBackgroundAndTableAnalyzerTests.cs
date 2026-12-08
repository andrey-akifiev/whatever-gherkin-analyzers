using Microsoft.CodeAnalysis;

namespace Whatever.Gherkin.Analyzers.Tests;

public class DuplicateTagAnalyzerTests
{
    [Fact]
    public async Task Distinct_tags_are_accepted()
    {
        const string content = """
            @feature
            Feature: F

              @a @b
              Scenario: S
                Given The user exists
            """;

        Assert.Empty(await AnalyzeAsync(content));
    }

    [Fact]
    public async Task The_same_tag_on_a_feature_and_a_scenario_is_accepted()
    {
        const string content = """
            @a
            Feature: F

              @a
              Scenario: S
                Given The user exists
            """;

        Assert.Empty(await AnalyzeAsync(content));
    }

    [Fact]
    public async Task A_repeated_tag_is_reported()
    {
        const string content = """
            Feature: F

              @slow @fast @slow
              Scenario: S
                Given The user exists
            """;

        var diagnostic = Assert.Single(await AnalyzeAsync(content));

        Assert.Equal("Tag '@slow' is duplicated", diagnostic.GetMessage());
        Assert.Equal("@slow", TextAt(content, diagnostic));
    }

    [Fact]
    public async Task Tag_comparison_is_case_insensitive()
    {
        const string content = """
            @A @a
            Feature: F

              Scenario: S
                Given The user exists
            """;

        var diagnostic = Assert.Single(await AnalyzeAsync(content));

        Assert.Equal("Tag '@a' is duplicated", diagnostic.GetMessage());
    }

    [Fact]
    public async Task Examples_tags_are_checked_on_their_own()
    {
        const string content = """
            Feature: F

              Scenario Outline: S
                Given The user <name> exists

                @row @row
                Examples:
                  | name |
                  | Ada  |
            """;

        var diagnostic = Assert.Single(await AnalyzeAsync(content));

        Assert.Equal("Tag '@row' is duplicated", diagnostic.GetMessage());
    }

    private static string TextAt(string content, Diagnostic diagnostic)
    {
        var span = diagnostic.Location.SourceSpan;
        return content.Substring(span.Start, span.Length);
    }

    private static Task<System.Collections.Immutable.ImmutableArray<Diagnostic>> AnalyzeAsync(string content) =>
        AnalyzerProbe.AnalyzeAsync(new DuplicateTagAnalyzer(), GherkinDiagnostics.DuplicateTagDiagnosticId, content);
}

public class BackgroundStepAnalyzerTests
{
    [Fact]
    public async Task Given_And_and_But_are_accepted_in_a_background()
    {
        const string content = """
            Feature: F

              Background:
                Given The user exists
                And The account exists
                But The account is locked

              Scenario: S
                When The user signs in
                Then The user is signed in
            """;

        Assert.Empty(await AnalyzeAsync(content));
    }

    [Fact]
    public async Task When_and_Then_cannot_appear_in_a_background()
    {
        const string content = """
            Feature: F

              Background:
                Given The user exists
                When The user signs in
                Then The user is signed in

              Scenario: S
                Given The user continues
            """;

        var diagnostics = await AnalyzeAsync(content);

        Assert.Equal(
            new[]
            {
                "Keyword 'When' cannot be used in a Background",
                "Keyword 'Then' cannot be used in a Background",
            },
            diagnostics.Select(diagnostic => diagnostic.GetMessage()).ToArray());
        Assert.Equal("Given", diagnostics[0].Properties[GherkinDiagnostics.KeywordProperty]);
    }

    [Fact]
    public async Task A_localized_background_uses_the_language_Given_keyword()
    {
        const string content = """
            # language: de
            Funktionalität: F

              Grundlage:
                Wenn Der Benutzer sich anmeldet

              Szenario: S
                Angenommen Der Benutzer existiert
            """;

        var diagnostic = Assert.Single(await AnalyzeAsync(content));

        Assert.Equal("Keyword 'Wenn' cannot be used in a Background", diagnostic.GetMessage());
        Assert.Equal("Angenommen", diagnostic.Properties[GherkinDiagnostics.KeywordProperty]);
    }

    private static Task<System.Collections.Immutable.ImmutableArray<Diagnostic>> AnalyzeAsync(string content) =>
        AnalyzerProbe.AnalyzeAsync(new BackgroundStepAnalyzer(), GherkinDiagnostics.BackgroundStepDiagnosticId, content);
}

public class DataTableShapeAnalyzerTests
{
    [Fact]
    public async Task A_rectangular_table_is_accepted()
    {
        const string content = """
            Feature: F

              Scenario: S
                Given The users are
                  | name | role  |
                  | Ada  | admin |
            """;

        Assert.Empty(await AnalyzeAsync(content));
    }

    [Fact]
    public async Task A_doc_string_is_not_a_data_table()
    {
        const string content = """"
            Feature: F

              Scenario: S
                Given A document
                  """
                  | name | role |
                  | Ada |
                  """
            """";

        Assert.Empty(await AnalyzeAsync(content));
    }

    [Fact]
    public async Task An_empty_cell_is_reported()
    {
        const string content = """
            Feature: F

              Scenario: S
                Given The users are
                  | name | role |
                  | Ada  |      |
            """;

        var diagnostic = Assert.Single(await AnalyzeAsync(content));

        Assert.Equal("Data table cell must not be empty", diagnostic.GetMessage());
    }

    [Fact]
    public async Task A_row_must_have_the_same_number_of_cells_as_the_first_row()
    {
        const string content = """
            Feature: F

              Scenario: S
                Given The users are
                  | name | role |
                  | Ada |
            """;

        var diagnostic = Assert.Single(await AnalyzeAsync(content));

        Assert.Equal("Data table row has 1 cell; expected 2", diagnostic.GetMessage());
    }

    [Fact]
    public async Task An_examples_table_is_not_a_step_data_table()
    {
        const string content = """
            Feature: F

              Scenario Outline: S
                Given The user <name> exists

                Examples:
                  | name |
                  |      |
            """;

        Assert.Empty(await AnalyzeAsync(content));
    }

    private static Task<System.Collections.Immutable.ImmutableArray<Diagnostic>> AnalyzeAsync(string content) =>
        AnalyzerProbe.AnalyzeAsync(new DataTableShapeAnalyzer(), GherkinDiagnostics.DataTableShapeDiagnosticId, content);
}
