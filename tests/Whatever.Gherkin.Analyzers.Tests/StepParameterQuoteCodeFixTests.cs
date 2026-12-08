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

public class StepParameterQuoteCodeFixTests
{
    private const string Steps = """
        public class Steps
        {
            [Given("The user {string} signs in")]
            public void GivenUser(string name) {}

            [Given("The user {string} has role {string}")]
            public void GivenRole(string name, string role) {}

            [Given("The message is {string}")]
            public void GivenMessage(string message) {}
        }
        """;

    [Fact]
    public async Task Code_fix_rewrites_a_single_quoted_parameter_with_double_quotes()
    {
        const string content = """
            Feature: F

              Scenario: S
                Given The user 'Ada' signs in
            """;

        var action = Assert.Single(await GetCodeActionsAsync(content));
        Assert.Equal("Use double quotes for the string parameter", action.Title);

        var fixedContent = Normalize(await ApplyAsync(action));

        Assert.Contains("Given The user \"Ada\" signs in", fixedContent);
        Assert.Empty(await AnalyzeAsync(fixedContent));
    }

    [Fact]
    public async Task Code_fix_escapes_double_quotes_and_unescapes_single_quotes_inside_the_parameter()
    {
        const string content = """
            Feature: F

              Scenario: S
                Given The message is 'say "hi"'
                And The message is 'it\'s'
            """;

        var fixedContent = Normalize(await ApplyAllAsync(content));

        Assert.Contains("Given The message is \"say \\\"hi\\\"\"", fixedContent);
        Assert.Contains("And The message is \"it's\"", fixedContent);
        Assert.Empty(await AnalyzeAsync(fixedContent));
    }

    [Fact]
    public async Task Code_fix_rewrites_every_single_quoted_parameter()
    {
        const string content = """
            Feature: F

              Scenario: S
                Given The user 'Ada' has role 'admin'
            """;

        var fixedContent = Normalize(await ApplyAllAsync(content));

        Assert.Contains("Given The user \"Ada\" has role \"admin\"", fixedContent);
        Assert.Empty(await AnalyzeAsync(fixedContent));
    }

    [Fact]
    public async Task Code_fix_rewrites_an_empty_parameter_and_a_backslash()
    {
        const string content = """
            Feature: F

              Scenario: S
                Given The user '' signs in
                And The message is 'a\\b'
            """;

        var fixedContent = Normalize(await ApplyAllAsync(content));

        Assert.Contains("Given The user \"\" signs in", fixedContent);
        Assert.Contains("And The message is \"a\\\\b\"", fixedContent);
        Assert.Empty(await AnalyzeAsync(fixedContent));
    }

    [Fact]
    public async Task Double_quoted_parameters_offer_no_fix()
    {
        const string content = """
            Feature: F

              Scenario: S
                Given The user "Ada" signs in
            """;

        Assert.Empty(await GetCodeActionsAsync(content));
    }

    private static string Normalize(string content) => content.Replace("\r\n", "\n");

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

        throw new InvalidOperationException("String parameter quote fixes did not converge.");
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
        var project = workspace.AddProject("StepParameterQuoteCodeFixTests", LanguageNames.CSharp);
        project = project.AddDocument("Steps.cs", SourceText.From(Steps, Encoding.UTF8)).Project;
        var feature = project.AddAdditionalDocument(
            "Login.feature",
            SourceText.From(content, Encoding.UTF8),
            filePath: "Login.feature");
        project = feature.Project;
        var featureText = await feature.GetTextAsync();
        var compilation = await project.GetCompilationAsync();
        var diagnostics = await compilation!.WithAnalyzers(
            ImmutableArray.Create<DiagnosticAnalyzer>(new StepParameterQuoteAnalyzer()),
            new AnalyzerOptions(ImmutableArray.Create<AdditionalText>(
                new InMemoryAdditionalText(feature.FilePath ?? "Login.feature", featureText))))
            .GetAnalyzerDiagnosticsAsync();

        var actions = new List<CodeAction>();
        var provider = new StepParameterQuoteCodeFixProvider();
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
            "StepParameterQuoteCodeFixTests",
            [CSharpSyntaxTree.ParseText(Steps)],
            options: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        var diagnostics = await compilation.WithAnalyzers(
            ImmutableArray.Create<DiagnosticAnalyzer>(new StepParameterQuoteAnalyzer()),
            new AnalyzerOptions(ImmutableArray.Create<AdditionalText>(
                new InMemoryAdditionalText("Login.feature", SourceText.From(content, Encoding.UTF8)))))
            .GetAnalyzerDiagnosticsAsync();
        return diagnostics
            .Where(diagnostic => diagnostic.Id == GherkinDiagnostics.StepParameterQuoteDiagnosticId)
            .ToImmutableArray();
    }
}
