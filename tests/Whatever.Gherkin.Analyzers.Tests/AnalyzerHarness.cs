using System.Collections.Immutable;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;

namespace Whatever.Gherkin.Analyzers.Tests;

internal static class AnalyzerHarness
{
    public static string Feature(string featureLine, string scenarioTitle = "[WE] example") =>
        featureLine + "\n  Scenario: " + scenarioTitle + "\n    Given something happens\n";

    public static async Task<ImmutableArray<Diagnostic>> AnalyzeAsync(params (string Path, string Content)[] files)
    {
        var compilation = CSharpCompilation.Create(
            "Whatever.Gherkin.AnalyzersTests",
            [CSharpSyntaxTree.ParseText(string.Empty)],
            options: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

        var additionalFiles = files
            .Select(file => (AdditionalText)new InMemoryAdditionalText(file.Path, SourceText.From(file.Content, Encoding.UTF8)))
            .ToImmutableArray();

        var compilationWithAnalyzers = compilation.WithAnalyzers(
            ImmutableArray.Create<DiagnosticAnalyzer>(new ProjectPrefixAnalyzer(), new HttpEndpointFeatureTitleAnalyzer()),
            new AnalyzerOptions(additionalFiles));

        var diagnostics = await compilationWithAnalyzers.GetAnalyzerDiagnosticsAsync();
        var unexpected = diagnostics
            .Where(diagnostic => diagnostic.Id is not (
                GherkinDiagnostics.PrefixDiagnosticId
                or GherkinDiagnostics.ParseDiagnosticId
                or GherkinDiagnostics.SettingsDiagnosticId
                or GherkinDiagnostics.HttpEndpointDiagnosticId))
            .ToArray();
        Assert.True(
            unexpected.Length == 0,
            "Unexpected analyzer diagnostics:" + Environment.NewLine + string.Join(Environment.NewLine, unexpected.Select(diagnostic => diagnostic.ToString())));

        return diagnostics;
    }
}
