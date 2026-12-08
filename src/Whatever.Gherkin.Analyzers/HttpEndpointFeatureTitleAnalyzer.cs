using System.Collections.Concurrent;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Whatever.Gherkin.Analyzers;

/// <summary>
/// When roslynsettings.json sets serviceNames, reports an error unless the Feature title contains
/// '&lt;ServiceName&gt; &gt; &lt;EndpointName&gt;' and, optionally, ' &gt; optional text'.
/// A missing serviceNames property skips this check.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class HttpEndpointFeatureTitleAnalyzer : DiagnosticAnalyzer
{
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
        ImmutableArray.Create(GherkinDiagnostics.HttpEndpointFeatureTitle, GherkinDiagnostics.SettingsInvalid);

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
            return;
        }

        var settings = RoslynSettings.Read(AdditionalFiles(context), file.Path, context.CancellationToken);
        if (settings.JsonError is not null)
        {
            return;
        }

        if (settings.ServiceNamesError is not null)
        {
            var path = settings.File?.Path ?? file.Path;
            if (reportedSettings.TryAdd(path + "\n" + settings.ServiceNamesError, 0))
            {
                var location = settings.File is null
                    ? GherkinFeatureReader.CreatePointLocation(path, text: null, line: 1, column: 1)
                    : GherkinFeatureReader.CreateSettingsLocation(settings.File, GherkinDiagnostics.ServiceNamesSettingName, context.CancellationToken);
                context.ReportDiagnostic(Diagnostic.Create(GherkinDiagnostics.SettingsInvalid, location, settings.ServiceNamesError));
            }

            return;
        }

        if (settings.ServiceNames is not { Count: > 0 } serviceNames)
        {
            return;
        }

        var title = feature.Name ?? string.Empty;
        if (HttpEndpointTitle.Contains(title, serviceNames))
        {
            return;
        }

        context.ReportDiagnostic(Diagnostic.Create(
            GherkinDiagnostics.HttpEndpointFeatureTitle,
            GherkinFeatureReader.CreateTitleLocation(file.Path, text, feature.Location.Line, title),
            ImmutableDictionary<string, string?>.Empty.Add(GherkinDiagnostics.ServiceNameProperty, serviceNames[0]),
            title,
            string.Join(", ", serviceNames)));
    }

    private static ImmutableArray<AdditionalText> AdditionalFiles(AdditionalFileAnalysisContext context)
    {
        var files = context.Options.AdditionalFiles;
        return files.IsDefault ? ImmutableArray<AdditionalText>.Empty : files;
    }
}
