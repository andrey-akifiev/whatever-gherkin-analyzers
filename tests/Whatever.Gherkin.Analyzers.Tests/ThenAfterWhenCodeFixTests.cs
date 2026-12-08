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

public class ThenAfterWhenCodeFixTests
{
    [Fact]
    public async Task Code_fix_replaces_When_with_And()
    {
        const string content = """
            Feature: F

              Scenario: S
                Then The user is signed in
                When The user signs in
            """;

        var action = Assert.Single(await GetCodeActionsAsync(content));
        Assert.Equal("Replace When with 'And'", action.Title);

        var fixedContent = Normalize(await ApplyAsync(action));

        Assert.Contains("Then The user is signed in", fixedContent);
        Assert.Contains("And The user signs in", fixedContent);
        Assert.DoesNotContain("When", fixedContent);
        Assert.Empty(await AnalyzeAsync(fixedContent));
    }

    [Fact]
    public async Task Code_fix_replaces_every_When_after_Then()
    {
        const string content = """
            Feature: F

              Scenario: S
                Then The user is signed in
                When The user signs in
                When The user signs out
            """;

        var fixedContent = Normalize(await ApplyAllAsync(content));

        Assert.Contains("And The user signs in", fixedContent);
        Assert.Contains("And The user signs out", fixedContent);
        Assert.Contains("Then The user is signed in", fixedContent);
        Assert.DoesNotContain("When", fixedContent);
        Assert.Empty(await AnalyzeAsync(fixedContent));
    }

    [Fact]
    public async Task Code_fix_uses_the_language_And_keyword()
    {
        const string content = """
            # language: de
            Funktionalität: Anmeldung

              Szenario: Erfolg
                Dann Der Benutzer ist angemeldet
                Wenn Der Benutzer sich anmeldet
            """;

        var fixedContent = Normalize(await ApplySingleAsync(content));

        Assert.Contains("Dann Der Benutzer ist angemeldet", fixedContent);
        Assert.Contains("Und Der Benutzer sich anmeldet", fixedContent);
        Assert.Empty(await AnalyzeAsync(fixedContent));
    }

    [Fact]
    public async Task Given_When_Then_offers_no_fix()
    {
        const string content = """
            Feature: F

              Scenario: S
                Given The user is known
                When The user signs in
                Then The user is signed in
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

        throw new InvalidOperationException("Then-after-When fixes did not converge.");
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
        var project = workspace.AddProject("ThenAfterWhenCodeFixTests", LanguageNames.CSharp);
        project = project.AddDocument("C.cs", SourceText.From("class C {}")).Project;
        var feature = project.AddAdditionalDocument(
            "Login.feature",
            SourceText.From(content, Encoding.UTF8),
            filePath: "Login.feature");
        project = feature.Project;
        var featureText = await feature.GetTextAsync();
        var compilation = await project.GetCompilationAsync();
        var diagnostics = await compilation!.WithAnalyzers(
            ImmutableArray.Create<DiagnosticAnalyzer>(new WhenAfterThenAnalyzer()),
            new AnalyzerOptions(ImmutableArray.Create<AdditionalText>(
                new InMemoryAdditionalText(feature.FilePath ?? "Login.feature", featureText))))
            .GetAnalyzerDiagnosticsAsync();

        var actions = new List<CodeAction>();
        var provider = new WhenAfterThenCodeFixProvider();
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
            "ThenAfterWhenCodeFixTests",
            [CSharpSyntaxTree.ParseText(string.Empty)],
            options: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        var diagnostics = await compilation.WithAnalyzers(
            ImmutableArray.Create<DiagnosticAnalyzer>(new WhenAfterThenAnalyzer()),
            new AnalyzerOptions(ImmutableArray.Create<AdditionalText>(
                new InMemoryAdditionalText("Login.feature", SourceText.From(content, Encoding.UTF8)))))
            .GetAnalyzerDiagnosticsAsync();
        return diagnostics
            .Where(diagnostic => diagnostic.Id == GherkinDiagnostics.WhenAfterThenDiagnosticId)
            .ToImmutableArray();
    }
}
