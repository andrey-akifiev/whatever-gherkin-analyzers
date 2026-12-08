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

public class CapitalizationCodeFixTests
{
    [Fact]
    public async Task Code_fix_capitalizes_a_step_keyword()
    {
        const string content = """
            Feature: F

              Scenario: S
                given The user is known
            """;

        var action = Assert.Single(await GetCodeActionsAsync(content));
        Assert.Equal("Capitalize keyword to 'Given'", action.Title);

        var fixedContent = Normalize(await ApplyAsync(action));

        Assert.Contains("    Given The user is known", fixedContent);
        Assert.Empty(await AnalyzeAsync(fixedContent));
    }

    [Fact]
    public async Task Code_fix_capitalizes_a_structural_keyword()
    {
        var fixedContent = Normalize(await ApplySingleAsync("feature: Sign in\n\n  Scenario: S\n    Given The user\n"));

        Assert.StartsWith("Feature: Sign in\n", fixedContent);
        Assert.Contains("Scenario: S", fixedContent);
    }

    [Fact]
    public async Task Code_fix_capitalizes_the_first_letter_of_the_step_text()
    {
        const string content = """
            Feature: F

              Scenario: S
                Given the user is known
                When the user signs in
                Then the user is signed in
            """;

        var fixedContent = Normalize(await ApplyAllAsync(content));

        Assert.Contains("Given The user is known", fixedContent);
        Assert.Contains("When The user signs in", fixedContent);
        Assert.Contains("Then The user is signed in", fixedContent);
        Assert.Empty(await AnalyzeAsync(fixedContent));
    }

    [Fact]
    public async Task Code_fix_capitalizes_a_lowercase_keyword_and_then_the_step_text()
    {
        const string content = """
            Feature: F

              Scenario: S
                given the user is known
            """;

        var fixedContent = Normalize(await ApplyAllAsync(content));

        Assert.Contains("    Given The user is known", fixedContent);
        Assert.Empty(await AnalyzeAsync(fixedContent));
    }

    [Fact]
    public async Task Code_fix_capitalizes_a_localized_step_text()
    {
        const string content = """
            # language: de
            Funktionalität: Anmeldung

              Szenario: Erfolg
                Angenommen der Benutzer existiert
            """;

        var fixedContent = Normalize(await ApplyAllAsync(content));

        Assert.Contains("Angenommen Der Benutzer existiert", fixedContent);
        Assert.Empty(await AnalyzeAsync(fixedContent));
    }

    [Fact]
    public async Task Doc_string_content_is_left_unchanged()
    {
        const string content = """"
            Feature: F

              Scenario: S
                Given A document:
                  """
                  given this stays inside the document
                  """
            """";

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

        throw new InvalidOperationException("Capitalization fixes did not converge.");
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
        var project = workspace.AddProject("CapitalizationCodeFixTests", LanguageNames.CSharp);
        project = project.AddDocument("C.cs", SourceText.From("class C {}")).Project;
        var feature = project.AddAdditionalDocument(
            "Login.feature",
            SourceText.From(content, Encoding.UTF8),
            filePath: "Login.feature");
        project = feature.Project;
        var featureText = await feature.GetTextAsync();
        var compilation = await project.GetCompilationAsync();
        var diagnostics = await compilation!.WithAnalyzers(
            ImmutableArray.Create<DiagnosticAnalyzer>(new KeywordCapitalizationAnalyzer(), new StepTextCapitalizationAnalyzer()),
            new AnalyzerOptions(ImmutableArray.Create<AdditionalText>(
                new InMemoryAdditionalText(feature.FilePath ?? "Login.feature", featureText))))
            .GetAnalyzerDiagnosticsAsync();

        var actions = new List<CodeAction>();
        CodeFixProvider[] providers =
        [
            new KeywordCapitalizationCodeFixProvider(),
            new StepTextCapitalizationCodeFixProvider(),
        ];
        foreach (var diagnostic in diagnostics)
        {
            foreach (var provider in providers.Where(provider => provider.FixableDiagnosticIds.Contains(diagnostic.Id)))
            {
                var context = new CodeFixContext(
                    project.Documents.Single(),
                    diagnostic.Location.SourceSpan,
                    ImmutableArray.Create(diagnostic),
                    (action, _) => actions.Add(action),
                    CancellationToken.None);
                await provider.RegisterCodeFixesAsync(context);
            }
        }

        return actions;
    }

    private static async Task<ImmutableArray<Diagnostic>> AnalyzeAsync(string content)
    {
        var compilation = CSharpCompilation.Create(
            "CapitalizationCodeFixTests",
            [CSharpSyntaxTree.ParseText(string.Empty)],
            options: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        var diagnostics = await compilation.WithAnalyzers(
            ImmutableArray.Create<DiagnosticAnalyzer>(new KeywordCapitalizationAnalyzer(), new StepTextCapitalizationAnalyzer()),
            new AnalyzerOptions(ImmutableArray.Create<AdditionalText>(
                new InMemoryAdditionalText("Login.feature", SourceText.From(content, Encoding.UTF8)))))
            .GetAnalyzerDiagnosticsAsync();
        return diagnostics
            .Where(diagnostic => diagnostic.Id is GherkinDiagnostics.KeywordCapitalizationDiagnosticId or GherkinDiagnostics.StepTextCapitalizationDiagnosticId)
            .ToImmutableArray();
    }
}
