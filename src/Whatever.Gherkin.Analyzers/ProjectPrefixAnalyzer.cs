using System.Collections.Concurrent;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using GherkinRule = global::Gherkin.Ast.Rule;
using GherkinScenario = global::Gherkin.Ast.Scenario;

namespace Whatever.Gherkin.Analyzers;

/// <summary>
/// When roslynsettings.json sets projectPrefix, reports an error if a Feature or Scenario title does not start with [projectPrefix].
/// A missing projectPrefix property skips this check.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class ProjectPrefixAnalyzer : DiagnosticAnalyzer
{
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
        ImmutableArray.Create(
            GherkinDiagnostics.TitleMustStartWithProjectPrefix,
            GherkinDiagnostics.FileCouldNotBeParsed,
            GherkinDiagnostics.SettingsInvalid);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(start =>
        {
            var reportedSettings = new ConcurrentDictionary<string, byte>(StringComparer.OrdinalIgnoreCase);
            start.RegisterAdditionalFileAction(fileContext => AnalyzeAdditionalFile(fileContext, reportedSettings));
        });
    }

    private static void AnalyzeAdditionalFile(
        AdditionalFileAnalysisContext context,
        ConcurrentDictionary<string, byte> reportedSettings)
    {
        var file = context.AdditionalFile;
        if (!file.Path.EndsWith(".feature", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var read = GherkinFeatureReader.Read(file, context.CancellationToken);
        if (read.Text is not { } text || read.Feature is not { } feature)
        {
            foreach (var failure in read.Failures)
            {
                var location = failure.Location is { Line: > 0 } parseLocation
                    ? GherkinFeatureReader.CreatePointLocation(file.Path, read.Text, parseLocation.Line, parseLocation.Column)
                    : GherkinFeatureReader.CreatePointLocation(file.Path, read.Text, line: 1, column: 1);
                context.ReportDiagnostic(Diagnostic.Create(GherkinDiagnostics.FileCouldNotBeParsed, location, failure.Message));
            }

            return;
        }

        var settings = RoslynSettings.Read(AdditionalFiles(context), file.Path, context.CancellationToken);
        if (settings.JsonError is not null)
        {
            ReportSettings(context, settings, settings.JsonError, propertyName: null, reportedSettings);
            return;
        }

        if (settings.ProjectPrefixError is not null)
        {
            ReportSettings(context, settings, settings.ProjectPrefixError, GherkinDiagnostics.ProjectPrefixSettingName, reportedSettings);
            return;
        }

        if (settings.ProjectPrefix is not { Length: > 0 } projectPrefix)
        {
            return;
        }

        var prefix = GherkinDiagnostics.FormatPrefix(projectPrefix);
        CheckTitle(context, file.Path, text, "Feature title", feature.Name, feature.Location.Line, prefix);
        foreach (var scenario in Scenarios(feature))
        {
            CheckTitle(context, file.Path, text, "Scenario title", scenario.Name, scenario.Location.Line, prefix);
        }
    }

    private static void CheckTitle(
        AdditionalFileAnalysisContext context,
        string path,
        Microsoft.CodeAnalysis.Text.SourceText text,
        string kind,
        string? name,
        int line,
        string prefix)
    {
        var title = name ?? string.Empty;
        if (title.StartsWith(prefix, StringComparison.Ordinal))
        {
            return;
        }

        context.ReportDiagnostic(Diagnostic.Create(
            GherkinDiagnostics.TitleMustStartWithProjectPrefix,
            GherkinFeatureReader.CreateTitleLocation(path, text, line, title),
            ImmutableDictionary<string, string?>.Empty.Add(GherkinDiagnostics.PrefixProperty, prefix),
            kind,
            title,
            prefix));
    }

    private static IEnumerable<GherkinScenario> Scenarios(global::Gherkin.Ast.Feature feature)
    {
        foreach (var child in feature.Children)
        {
            switch (child)
            {
                case GherkinScenario scenario:
                    yield return scenario;
                    break;
                case GherkinRule rule:
                    foreach (var nested in rule.Children)
                    {
                        if (nested is GherkinScenario nestedScenario)
                        {
                            yield return nestedScenario;
                        }
                    }

                    break;
            }
        }
    }

    private static void ReportSettings(
        AdditionalFileAnalysisContext context,
        RoslynSettings settings,
        string error,
        string? propertyName,
        ConcurrentDictionary<string, byte> reportedSettings)
    {
        var path = settings.File?.Path ?? context.AdditionalFile.Path;
        if (!reportedSettings.TryAdd(path + "\n" + error, 0))
        {
            return;
        }

        var location = settings.File is null
            ? GherkinFeatureReader.CreatePointLocation(path, text: null, line: 1, column: 1)
            : GherkinFeatureReader.CreateSettingsLocation(settings.File, propertyName, context.CancellationToken);
        context.ReportDiagnostic(Diagnostic.Create(GherkinDiagnostics.SettingsInvalid, location, error));
    }

    private static ImmutableArray<AdditionalText> AdditionalFiles(AdditionalFileAnalysisContext context)
    {
        var files = context.Options.AdditionalFiles;
        return files.IsDefault ? ImmutableArray<AdditionalText>.Empty : files;
    }
}
