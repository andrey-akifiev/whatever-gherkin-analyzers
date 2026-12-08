using System.Collections.Immutable;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;

namespace Whatever.Gherkin.Analyzers.Tests;

public class TagOrderAnalyzerTests
{
    [Theory]
    [InlineData("@a @b")]
    [InlineData("@a @B")]
    [InlineData("@A @a")]
    [InlineData("@a @A")]
    [InlineData("@a @a")]
    [InlineData("@a")]
    public async Task Sorted_and_single_tags_are_accepted(string tags)
    {
        var diagnostics = await AnalyzeAsync(tags + "\nFeature: F\n\n  Scenario: S\n    Given x\n");

        Assert.Empty(diagnostics);
    }

    [Fact]
    public async Task Feature_without_tags_is_accepted()
    {
        Assert.Empty(await AnalyzeAsync("Feature: F\n\n  Scenario: S\n    Given x\n"));
    }

    [Fact]
    public async Task Tags_on_one_line_must_be_alphabetical()
    {
        var diagnostic = Assert.Single(await AnalyzeAsync("@b @a\nFeature: F\n\n  Scenario: S\n    Given x\n"));

        Assert.Equal("Tags '@b', '@a' must be in alphabetical order", diagnostic.GetMessage());
        Assert.Equal("@a\n@b", diagnostic.Properties[GherkinDiagnostics.SortedTagsProperty]);
        Assert.Equal("@b @a", TextAt("@b @a\nFeature: F\n\n  Scenario: S\n    Given x\n", diagnostic));
    }

    [Fact]
    public async Task Comparison_is_case_insensitive()
    {
        var diagnostic = Assert.Single(await AnalyzeAsync("@B @a\nFeature: F\n\n  Scenario: S\n    Given x\n"));

        Assert.Equal("Tags '@B', '@a' must be in alphabetical order", diagnostic.GetMessage());
        Assert.Equal("@a\n@B", diagnostic.Properties[GherkinDiagnostics.SortedTagsProperty]);
    }

    [Fact]
    public async Task Equal_tags_keep_their_original_order()
    {
        var diagnostic = Assert.Single(await AnalyzeAsync("@b @A @a\nFeature: F\n\n  Scenario: S\n    Given x\n"));

        Assert.Equal("@A\n@a\n@b", diagnostic.Properties[GherkinDiagnostics.SortedTagsProperty]);
    }

    [Fact]
    public async Task Tags_on_separate_lines_belong_to_one_list()
    {
        const string content = """
            @c
            @a
            Feature: F

              Scenario: S
                Given x
            """;

        var diagnostic = Assert.Single(await AnalyzeAsync(content));

        Assert.Equal("Tags '@c', '@a' must be in alphabetical order", diagnostic.GetMessage());
        Assert.Equal("@c\n@a", TextAt(content, diagnostic));
    }

    [Fact]
    public async Task Feature_tags_and_scenario_tags_are_ordered_separately()
    {
        const string content = """
            @b
            Feature: F

              @a
              Scenario: S
                Given x
            """;

        Assert.Empty(await AnalyzeAsync(content));
    }

    [Fact]
    public async Task Only_the_unsorted_scenario_list_is_reported()
    {
        const string content = """
            @a @b
            Feature: F

              @b @a
              Scenario: S
                Given x
            """;

        var diagnostic = Assert.Single(await AnalyzeAsync(content));

        Assert.Equal("Tags '@b', '@a' must be in alphabetical order", diagnostic.GetMessage());
        Assert.Equal("@b @a", TextAt(content, diagnostic));
    }

    [Fact]
    public async Task Rule_tags_must_be_alphabetical()
    {
        const string content = """
            Feature: F

              @b @a
              Rule: group

                Scenario: S
                  Given x
            """;

        var diagnostic = Assert.Single(await AnalyzeAsync(content));

        Assert.Equal("Tags '@b', '@a' must be in alphabetical order", diagnostic.GetMessage());
    }

    [Fact]
    public async Task Examples_tags_must_be_alphabetical()
    {
        const string content = """
            Feature: F

              Scenario Outline: add
                Given <n>

                @b @a
                Examples:
                  | n |
                  | 1 |
            """;

        var diagnostic = Assert.Single(await AnalyzeAsync(content));

        Assert.Equal("Tags '@b', '@a' must be in alphabetical order", diagnostic.GetMessage());
    }

    [Fact]
    public async Task Unparseable_file_has_no_tag_order_diagnostic()
    {
        Assert.Empty(await AnalyzeAsync("this is not gherkin\n"));
    }

    [Fact]
    public async Task Non_feature_file_is_ignored()
    {
        Assert.Empty(await AnalyzeAsync(("Notes.txt", "@b @a\n")));
    }

    [Fact]
    public async Task Only_the_unsorted_file_is_reported()
    {
        var diagnostics = await AnalyzeAsync(
            ("Good.feature", "@a @b\nFeature: F\n\n  Scenario: S\n    Given x\n"),
            ("Bad.feature", "@b @a\nFeature: F\n\n  Scenario: S\n    Given x\n"));

        var diagnostic = Assert.Single(diagnostics);
        Assert.EndsWith("Bad.feature", diagnostic.Location.GetLineSpan().Path);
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
            "TagOrderAnalyzerTests",
            [CSharpSyntaxTree.ParseText(string.Empty)],
            options: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        var additionalFiles = files
            .Select(file => (AdditionalText)new InMemoryAdditionalText(file.Path, SourceText.From(file.Content, Encoding.UTF8)))
            .ToImmutableArray();
        var diagnostics = await compilation
            .WithAnalyzers(ImmutableArray.Create<DiagnosticAnalyzer>(new TagOrderAnalyzer()), new AnalyzerOptions(additionalFiles))
            .GetAnalyzerDiagnosticsAsync();
        return diagnostics.Where(diagnostic => diagnostic.Id == GherkinDiagnostics.TagOrderDiagnosticId).ToImmutableArray();
    }
}
