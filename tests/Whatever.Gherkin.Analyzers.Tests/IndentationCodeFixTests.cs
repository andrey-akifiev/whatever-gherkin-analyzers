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

public class IndentationCodeFixTests
{
    [Fact]
    public async Task Code_fix_indents_a_scenario_by_two_spaces()
    {
        const string content = """
            Feature: F

            Scenario: A known user signs in
                Given the user is known
            """;

        var action = Assert.Single(await GetCodeActionsAsync(content));
        Assert.Equal("Reindent to 2 spaces", action.Title);

        var fixedContent = Normalize(await ApplyAsync(action));

        Assert.Contains("  Scenario: A known user signs in", fixedContent);
        Assert.Contains("    Given the user is known", fixedContent);
        Assert.Empty(await AnalyzeAsync(fixedContent));
    }

    [Fact]
    public async Task Code_fix_removes_extra_step_indentation()
    {
        const string content = """
            Feature: F

              Scenario: S
                  Given x
            """;

        var fixedContent = Normalize(await ApplySingleAsync(content));

        Assert.Contains("    Given x", fixedContent);
        Assert.DoesNotContain("      Given", fixedContent);
        Assert.Empty(await AnalyzeAsync(fixedContent));
    }

    [Fact]
    public async Task Code_fix_replaces_a_tab_with_spaces()
    {
        var fixedContent = Normalize(await ApplySingleAsync("Feature: F\n\n\tScenario: S\n    Given x\n"));

        Assert.Contains("\n  Scenario: S\n", fixedContent);
        Assert.DoesNotContain("\t", fixedContent);
        Assert.Empty(await AnalyzeAsync(fixedContent));
    }

    [Fact]
    public async Task Code_fix_moves_doc_string_delimiters_and_leaves_the_content()
    {
        const string content = """"
            Feature: F

              Scenario: S
                Given a doc:
                """
                hello
                """
            """";

        var fixedContent = await ApplyAllAsync(content);

        Assert.Contains("      \"\"\"\n    hello\n      \"\"\"", Normalize(fixedContent));
        Assert.Empty(await AnalyzeAsync(fixedContent));
    }

    [Fact]
    public async Task Code_fix_keeps_a_localized_keyword()
    {
        const string content = """
            # language: de
            Funktionalität: Anmeldung

            Szenario: Erfolg
                Angenommen etwas
            """;

        var fixedContent = Normalize(await ApplySingleAsync(content));

        Assert.Contains("Funktionalität: Anmeldung", fixedContent);
        Assert.Contains("  Szenario: Erfolg", fixedContent);
        Assert.Contains("    Angenommen etwas", fixedContent);
        Assert.Empty(await AnalyzeAsync(fixedContent));
    }

    [Fact]
    public async Task Applying_each_fix_converges_on_two_space_nesting()
    {
        const string content = """
            Feature: F

            Scenario: S
              Given x
              | a |
            """;

        var fixedContent = Normalize(await ApplyAllAsync(content));

        Assert.Equal(
            """
            Feature: F

              Scenario: S
                Given x
                  | a |
            """,
            fixedContent);
        Assert.Empty(await AnalyzeAsync(fixedContent));
    }

    [Fact]
    public async Task Correct_indentation_offers_no_fix()
    {
        const string content = """
            Feature: F

              Scenario: S
                Given x
            """;

        Assert.Empty(await GetCodeActionsAsync(content));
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

        throw new InvalidOperationException("Indentation fixes did not converge.");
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
        var project = workspace.AddProject("IndentationCodeFixTests", LanguageNames.CSharp);
        project = project.AddDocument("C.cs", SourceText.From("class C {}")).Project;
        var feature = project.AddAdditionalDocument(
            "Login.feature",
            SourceText.From(content, Encoding.UTF8),
            filePath: "Login.feature");
        project = feature.Project;
        var featureText = await feature.GetTextAsync();
        var compilation = await project.GetCompilationAsync();
        var diagnostics = await compilation!.WithAnalyzers(
            ImmutableArray.Create<DiagnosticAnalyzer>(new IndentationAnalyzer()),
            new AnalyzerOptions(ImmutableArray.Create<AdditionalText>(
                new InMemoryAdditionalText(feature.FilePath ?? "Login.feature", featureText))))
            .GetAnalyzerDiagnosticsAsync();

        var actions = new List<CodeAction>();
        var provider = new IndentationCodeFixProvider();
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

        return actions
            .OrderBy(action => action.Title)
            .ToArray();
    }

    private static async Task<ImmutableArray<Diagnostic>> AnalyzeAsync(string content)
    {
        var compilation = CSharpCompilation.Create(
            "IndentationCodeFixTests",
            [CSharpSyntaxTree.ParseText(string.Empty)],
            options: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        var diagnostics = await compilation.WithAnalyzers(
            ImmutableArray.Create<DiagnosticAnalyzer>(new IndentationAnalyzer()),
            new AnalyzerOptions(ImmutableArray.Create<AdditionalText>(
                new InMemoryAdditionalText("Login.feature", SourceText.From(content, Encoding.UTF8)))))
            .GetAnalyzerDiagnosticsAsync();
        return diagnostics.Where(diagnostic => diagnostic.Id == GherkinDiagnostics.IndentationDiagnosticId).ToImmutableArray();
    }
}
