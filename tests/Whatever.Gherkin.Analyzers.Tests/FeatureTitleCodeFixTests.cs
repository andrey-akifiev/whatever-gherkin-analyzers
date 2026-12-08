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

public class FeatureTitleCodeFixTests
{
    private static readonly string PrefixSettings = SettingsJson.Create(projectPrefix: "WE");

    private static readonly string EndpointSettings = SettingsJson.Create(serviceNames: ["Account"]);

    [Theory]
    [InlineData("Feature: Sign in", "Feature: [WE] Sign in")]
    [InlineData("Feature: [we] Sign in", "Feature: [WE] [we] Sign in")]
    [InlineData("Feature: prefix [WE]", "Feature: [WE] prefix [WE]")]
    [InlineData("Feature:", "Feature: [WE]")]
    [InlineData("Feature: Feature", "Feature: [WE] Feature")]
    public async Task Code_fix_adds_the_project_prefix(string featureLine, string expectedLine)
    {
        var fixedContent = await ApplyFixAsync(Feature(featureLine), PrefixSettings);

        Assert.StartsWith(expectedLine, fixedContent.Replace("\r\n", "\n"));
        Assert.Empty(await AnalyzeAsync(fixedContent, PrefixSettings));
    }

    [Fact]
    public async Task Code_fix_keeps_a_localized_feature_keyword()
    {
        const string content = """
            # language: de
            Funktionalität: Anmeldung
              Szenario: [WE] Erfolg
                Angenommen der Benutzer existiert
            """;

        var fixedContent = await ApplyFixAsync(content, PrefixSettings);

        Assert.Contains("Funktionalität: [WE] Anmeldung", fixedContent.Replace("\r\n", "\n"));
        Assert.Empty(await AnalyzeAsync(fixedContent, PrefixSettings));
    }

    [Fact]
    public async Task Parse_errors_do_not_offer_a_code_fix()
    {
        var actions = await GetCodeActionsAsync("this is not gherkin", PrefixSettings);

        Assert.Empty(actions);
    }

    [Theory]
    [InlineData("Feature: Sign in", "Feature: Account > EndpointName")]
    [InlineData("Feature: [WE] Sign in", "Feature: [WE] Account > EndpointName")]
    [InlineData("Feature:", "Feature: Account > EndpointName")]
    [InlineData("Feature: [WE] Act > SignIn", "Feature: [WE] Account > SignIn")]
    [InlineData("Feature: [WE] Act > SignIn > Returns the invoice", "Feature: [WE] Account > SignIn > Returns the invoice")]
    public async Task Code_fix_inserts_a_service_endpoint(string featureLine, string expectedLine)
    {
        var action = Assert.Single(await GetCodeActionsAsync(Feature(featureLine), EndpointSettings));
        Assert.Equal("Set the feature title to '" + expectedLine["Feature: ".Length..] + "'", action.Title);

        var fixedContent = await ApplyFixAsync(Feature(featureLine), EndpointSettings);

        Assert.StartsWith(expectedLine, fixedContent.Replace("\r\n", "\n"));
        Assert.Empty(await AnalyzeAsync(fixedContent, EndpointSettings));
    }

    [Fact]
    public async Task Code_fix_adds_the_prefix_to_a_scenario_title()
    {
        const string content = """
            Feature: [WE] Sign in
              Scenario: A known user signs in
                Given something happens
            """;

        var fixedContent = await ApplyFixAsync(content, PrefixSettings);

        Assert.Contains("Scenario: [WE] A known user signs in", fixedContent.Replace("\r\n", "\n"));
        Assert.Contains("Feature: [WE] Sign in", fixedContent.Replace("\r\n", "\n"));
        Assert.Empty(await AnalyzeAsync(fixedContent, PrefixSettings));
    }

    private static string Feature(string featureLine) =>
        featureLine + "\n  Scenario: [WE] example\n    Given something happens\n";

    private static async Task<string> ApplyFixAsync(string content, string settings)
    {
        var action = Assert.Single(await GetCodeActionsAsync(content, settings));
        var operations = await action.GetOperationsAsync(CancellationToken.None);
        var apply = Assert.IsType<ApplyChangesOperation>(Assert.Single(operations));
        var document = apply.ChangedSolution.Projects.Single().AdditionalDocuments.Single();
        var text = await document.GetTextAsync();
        return text.ToString();
    }

    private static async Task<IReadOnlyList<CodeAction>> GetCodeActionsAsync(string content, string? settings = null)
    {
        using var workspace = new AdhocWorkspace();
        var project = workspace.AddProject("Whatever.Gherkin.AnalyzersCodeFixTests", LanguageNames.CSharp);
        project = project.AddDocument("C.cs", SourceText.From("class C {}")).Project;
        var feature = project.AddAdditionalDocument(
            "Login.feature",
            SourceText.From(content, Encoding.UTF8),
            filePath: "Login.feature");
        project = feature.Project;

        var featurePath = feature.FilePath ?? "Login.feature";
        var featureText = await feature.GetTextAsync();
        var additionalFiles = new List<AdditionalText>
        {
            new InMemoryAdditionalText(featurePath, featureText),
        };
        if (settings is not null)
        {
            additionalFiles.Add(new InMemoryAdditionalText("roslynsettings.json", SourceText.From(settings, Encoding.UTF8)));
        }

        var compilation = await project.GetCompilationAsync();
        var diagnostics = await compilation!.WithAnalyzers(
            ImmutableArray.Create<DiagnosticAnalyzer>(new ProjectPrefixAnalyzer(), new HttpEndpointFeatureTitleAnalyzer()),
            new AnalyzerOptions(additionalFiles.ToImmutableArray()))
            .GetAnalyzerDiagnosticsAsync();

        var actions = new List<CodeAction>();
        CodeFixProvider[] providers = [new ProjectPrefixCodeFixProvider(), new HttpEndpointFeatureTitleCodeFixProvider()];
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

    private static async Task<ImmutableArray<Diagnostic>> AnalyzeAsync(string content, string? settings = null)
    {
        var files = new List<AdditionalText>
        {
            new InMemoryAdditionalText("Login.feature", SourceText.From(content, Encoding.UTF8)),
        };
        if (settings is not null)
        {
            files.Add(new InMemoryAdditionalText("roslynsettings.json", SourceText.From(settings, Encoding.UTF8)));
        }

        var compilation = CSharpCompilation.Create(
            "Whatever.Gherkin.AnalyzersCodeFixTests",
            [CSharpSyntaxTree.ParseText(string.Empty)],
            options: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        var compilationWithAnalyzers = compilation.WithAnalyzers(
            ImmutableArray.Create<DiagnosticAnalyzer>(new ProjectPrefixAnalyzer(), new HttpEndpointFeatureTitleAnalyzer()),
            new AnalyzerOptions(files.ToImmutableArray()));
        return (await compilationWithAnalyzers.GetAnalyzerDiagnosticsAsync())
            .Where(diagnostic => diagnostic.Id is GherkinDiagnostics.PrefixDiagnosticId or GherkinDiagnostics.HttpEndpointDiagnosticId)
            .ToImmutableArray();
    }
}
