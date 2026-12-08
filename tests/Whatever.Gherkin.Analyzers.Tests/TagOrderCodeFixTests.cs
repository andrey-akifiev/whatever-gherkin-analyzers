using System.Collections.Immutable;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;
using Whatever.Gherkin.Analyzers.CodeFixes;

namespace Whatever.Gherkin.Analyzers.Tests;

public class TagOrderCodeFixTests
{
    [Fact]
    public async Task Code_fix_sorts_tags_on_one_line()
    {
        const string content = """
            @b @a
            Feature: F

              Scenario: S
                Given x
            """;

        var action = Assert.Single(await GetCodeActionsAsync(content));
        Assert.Equal("Sort tags alphabetically", action.Title);

        var fixedContent = Normalize(await ApplyAsync(action));

        Assert.StartsWith("@a @b\nFeature: F", fixedContent);
        Assert.Empty(await AnalyzeAsync(fixedContent));
    }

    [Fact]
    public async Task Code_fix_keeps_the_spaces_between_tags()
    {
        var fixedContent = Normalize(await ApplySingleAsync("@bb  @a\nFeature: F\n\n  Scenario: S\n    Given x\n"));

        Assert.StartsWith("@a  @bb\n", fixedContent);
        Assert.Empty(await AnalyzeAsync(fixedContent));
    }

    [Fact]
    public async Task Code_fix_sorts_tags_on_separate_lines_and_keeps_a_comment()
    {
        const string content = """
            @c
            # keep me
            @a
            Feature: F

              Scenario: S
                Given x
            """;

        var fixedContent = Normalize(await ApplySingleAsync(content));

        Assert.Equal(
            Normalize("""
                @a
                # keep me
                @c
                Feature: F

                  Scenario: S
                    Given x
                """),
            fixedContent);
        Assert.Empty(await AnalyzeAsync(fixedContent));
    }

    [Fact]
    public async Task Code_fix_sorts_only_the_unsorted_list()
    {
        const string content = """
            @a @b
            Feature: F

              @b @a
              Scenario: S
                Given x
            """;

        var fixedContent = Normalize(await ApplySingleAsync(content));

        Assert.Contains("@a @b\nFeature: F", fixedContent);
        Assert.Contains("  @a @b\n  Scenario: S", fixedContent);
        Assert.Empty(await AnalyzeAsync(fixedContent));
    }

    [Fact]
    public async Task Code_fix_puts_the_lowercase_tag_first_when_only_case_differs_from_order()
    {
        var fixedContent = Normalize(await ApplySingleAsync("@B @a\nFeature: F\n\n  Scenario: S\n    Given x\n"));

        Assert.StartsWith("@a @B\n", fixedContent);
    }

    [Fact]
    public async Task Applying_each_fix_sorts_every_tag_list()
    {
        const string content = """
            @b @a
            Feature: F

              @d @c
              Rule: group

                @f @e
                Scenario: S
                  Given x
            """;

        var fixedContent = Normalize(await ApplyAllAsync(content));

        Assert.Contains("@a @b\nFeature: F", fixedContent);
        Assert.Contains("  @c @d\n  Rule: group", fixedContent);
        Assert.Contains("    @e @f\n    Scenario: S", fixedContent);
        Assert.Empty(await AnalyzeAsync(fixedContent));
    }

    [Fact]
    public async Task Sorted_tags_offer_no_fix()
    {
        Assert.Empty(await GetCodeActionsAsync("@a @b\nFeature: F\n\n  Scenario: S\n    Given x\n"));
    }

    private static string Normalize(string content) => content.Replace("\r\n", "\n");

    private static async Task<string> ApplySingleAsync(string content)
    {
        var action = Assert.Single(await GetCodeActionsAsync(content));
        return await ApplyAsync(action);
    }

    private static async Task<string> ApplyAllAsync(string content)
    {
        for (var attempt = 0; attempt < 10; attempt++)
        {
            var actions = await GetCodeActionsAsync(content);
            if (actions.Count == 0)
            {
                return content;
            }

            content = await ApplyAsync(actions[0]);
        }

        throw new InvalidOperationException("Tag order fixes did not converge.");
    }

    private static async Task<string> ApplyAsync(CodeAction action)
    {
        var operations = await action.GetOperationsAsync(CancellationToken.None);
        var apply = Assert.IsType<ApplyChangesOperation>(Assert.Single(operations));
        var document = apply.ChangedSolution.Projects.Single().AdditionalDocuments.Single();
        return (await document.GetTextAsync()).ToString();
    }

    private static async Task<IReadOnlyList<CodeAction>> GetCodeActionsAsync(string content)
    {
        using var workspace = new AdhocWorkspace();
        var project = workspace.AddProject("TagOrderCodeFixTests", LanguageNames.CSharp);
        project = project.AddDocument("C.cs", SourceText.From("class C {}")).Project;
        var feature = project.AddAdditionalDocument(
            "Login.feature",
            SourceText.From(content, Encoding.UTF8),
            filePath: "Login.feature");
        project = feature.Project;
        var featureText = await feature.GetTextAsync();
        var compilation = await project.GetCompilationAsync();
        var diagnostics = await compilation!.WithAnalyzers(
            ImmutableArray.Create<DiagnosticAnalyzer>(new TagOrderAnalyzer()),
            new AnalyzerOptions(ImmutableArray.Create<AdditionalText>(
                new InMemoryAdditionalText(feature.FilePath ?? "Login.feature", featureText))))
            .GetAnalyzerDiagnosticsAsync();

        var actions = new List<CodeAction>();
        var provider = new TagOrderCodeFixProvider();
        foreach (var diagnostic in diagnostics.Where(diagnostic => provider.FixableDiagnosticIds.Contains(diagnostic.Id)))
        {
            var context = new CodeFixContext(
                project.Documents.Single(),
                diagnostic.Location.SourceSpan,
                ImmutableArray.Create(diagnostic),
                (action, _) => actions.Add(action),
                CancellationToken.None);
            await provider.RegisterCodeFixesAsync(context);
        }

        return actions;
    }

    private static async Task<ImmutableArray<Diagnostic>> AnalyzeAsync(string content)
    {
        var compilation = CSharpCompilation.Create(
            "TagOrderCodeFixTests",
            [CSharpSyntaxTree.ParseText(string.Empty)],
            options: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        var diagnostics = await compilation.WithAnalyzers(
            ImmutableArray.Create<DiagnosticAnalyzer>(new TagOrderAnalyzer()),
            new AnalyzerOptions(ImmutableArray.Create<AdditionalText>(
                new InMemoryAdditionalText("Login.feature", SourceText.From(content, Encoding.UTF8)))))
            .GetAnalyzerDiagnosticsAsync();
        return diagnostics.Where(diagnostic => diagnostic.Id == GherkinDiagnostics.TagOrderDiagnosticId).ToImmutableArray();
    }
}
