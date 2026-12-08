using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Whatever.Gherkin.Analyzers.Tests;

public class FeatureTitleAnalyzerTests
{
    [Theory]
    [InlineData("Feature: [WE] Sign in")]
    [InlineData("Feature: [WE]")]
    [InlineData("Feature: [WE]Sign in")]
    [InlineData("Feature:   [WE] Sign in")]
    [InlineData("Feature: Sign in")]
    public async Task Missing_project_prefix_is_not_checked(string featureLine)
    {
        var diagnostics = await AnalyzerHarness.AnalyzeAsync(("Login.feature", AnalyzerHarness.Feature(featureLine)));

        Assert.DoesNotContain(diagnostics, diagnostic => diagnostic.Id == GherkinDiagnostics.PrefixDiagnosticId);
    }

    [Theory]
    [InlineData("Feature: [WE] Sign in")]
    [InlineData("Feature: [WE]")]
    [InlineData("Feature: [WE]Sign in")]
    [InlineData("Feature:   [WE] Sign in")]
    [InlineData("Feature: [WE] Feature")]
    public async Task Feature_title_with_the_configured_prefix_produces_no_prefix_diagnostic(string featureLine)
    {
        var diagnostics = await AnalyzerHarness.AnalyzeAsync(
            ("Login.feature", AnalyzerHarness.Feature(featureLine)),
            ("roslynsettings.json", SettingsJson.Create(projectPrefix: "WE")));

        Assert.DoesNotContain(diagnostics, diagnostic => diagnostic.Id == GherkinDiagnostics.PrefixDiagnosticId);
    }

    [Theory]
    [InlineData("Feature: Sign in", "Sign in")]
    [InlineData("Feature: [we] Sign in", "[we] Sign in")]
    [InlineData("Feature: WE Sign in", "WE Sign in")]
    [InlineData("Feature: prefix [WE]", "prefix [WE]")]
    [InlineData("Feature:", "")]
    [InlineData("Feature: Feature", "Feature")]
    public async Task Feature_title_without_the_configured_prefix_is_an_error(string featureLine, string title)
    {
        var content = AnalyzerHarness.Feature(featureLine);
        var diagnostic = Assert.Single(await AnalyzerHarness.AnalyzeAsync(
            ("Login.feature", content),
            ("roslynsettings.json", SettingsJson.Create(projectPrefix: "WE"))));

        Assert.Equal(GherkinDiagnostics.PrefixDiagnosticId, diagnostic.Id);
        Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
        Assert.Contains("Feature title '" + title + "' must start with '[WE]'", diagnostic.GetMessage());
        Assert.Equal("[WE]", diagnostic.Properties[GherkinDiagnostics.PrefixProperty]);
        Assert.EndsWith("Login.feature", diagnostic.Location.GetLineSpan().Path.Replace('\\', '/'));

        var span = diagnostic.Location.SourceSpan;
        if (title.Length == 0)
        {
            Assert.Equal(featureLine, content.Substring(span.Start, span.Length));
        }
        else
        {
            Assert.Equal(title, content.Substring(span.Start, span.Length));
        }
    }

    [Fact]
    public async Task Service_names_without_a_project_prefix_do_not_check_the_prefix()
    {
        var diagnostics = await AnalyzerHarness.AnalyzeAsync(
            ("Login.feature", AnalyzerHarness.Feature("Feature: Sign in")),
            ("roslynsettings.json", SettingsJson.Create(serviceNames: ["Account"])));

        Assert.DoesNotContain(diagnostics, diagnostic => diagnostic.Id == GherkinDiagnostics.PrefixDiagnosticId);
    }

    [Fact]
    public async Task Scenario_outline_and_scenarios_under_a_rule_must_start_with_the_prefix()
    {
        const string content = """
            Feature: [WE] Orders
              Background:
                Given a catalog

              Scenario Outline: <count> items
                Given <count> items
                Examples:
                  | count |
                  | 10    |

              Rule: wholesale pricing
                Scenario: bulk order
                  Given 10 items
            """;

        var diagnostics = await AnalyzerHarness.AnalyzeAsync(
            ("Orders.feature", content),
            ("roslynsettings.json", SettingsJson.Create(projectPrefix: "WE")));

        Assert.Equal(2, diagnostics.Length);
        Assert.All(diagnostics, diagnostic => Assert.Equal(GherkinDiagnostics.PrefixDiagnosticId, diagnostic.Id));
        Assert.Contains(diagnostics, diagnostic => diagnostic.GetMessage().Contains("Scenario title '<count> items' must start with '[WE]'"));
        Assert.Contains(diagnostics, diagnostic => diagnostic.GetMessage().Contains("Scenario title 'bulk order' must start with '[WE]'"));
    }

    [Fact]
    public async Task Rule_and_background_titles_are_not_checked()
    {
        const string content = """
            Feature: [WE] Orders
              Background:
                Given a catalog

              Rule: wholesale pricing
                Scenario: [WE] bulk order
                  Given 10 items
            """;

        Assert.Empty(await AnalyzerHarness.AnalyzeAsync(
            ("Orders.feature", content),
            ("roslynsettings.json", SettingsJson.Create(projectPrefix: "WE"))));
    }

    [Fact]
    public async Task Scenario_prefix_does_not_satisfy_the_feature_title()
    {
        const string content = """
            Feature: Orders
              Scenario: [WE] bulk
                Given 10 items
            """;

        var diagnostic = Assert.Single(await AnalyzerHarness.AnalyzeAsync(
            ("Orders.feature", content),
            ("roslynsettings.json", SettingsJson.Create(projectPrefix: "WE"))));
        Assert.Equal(GherkinDiagnostics.PrefixDiagnosticId, diagnostic.Id);
        Assert.Equal("Orders", content.Substring(diagnostic.Location.SourceSpan.Start, diagnostic.Location.SourceSpan.Length));
    }

    [Fact]
    public async Task Localized_feature_keyword_still_requires_the_prefix()
    {
        const string valid = """
            # language: de
            Funktionalität: [WE] Anmeldung
              Szenario: [WE] Erfolg
                Angenommen der Benutzer existiert
            """;
        const string invalid = """
            # language: de
            Funktionalität: Anmeldung
              Szenario: [WE] Erfolg
                Angenommen der Benutzer existiert
            """;

        Assert.Empty(await AnalyzerHarness.AnalyzeAsync(
            ("Anmeldung.feature", valid),
            ("roslynsettings.json", SettingsJson.Create(projectPrefix: "WE"))));

        var diagnostic = Assert.Single(await AnalyzerHarness.AnalyzeAsync(
            ("Anmeldung.feature", invalid),
            ("roslynsettings.json", SettingsJson.Create(projectPrefix: "WE"))));
        Assert.Equal("Anmeldung", invalid.Substring(diagnostic.Location.SourceSpan.Start, diagnostic.Location.SourceSpan.Length));
    }

    [Fact]
    public async Task Non_feature_files_are_ignored()
    {
        Assert.Empty(await AnalyzerHarness.AnalyzeAsync(("notes.txt", "this is not gherkin")));
    }

    [Fact]
    public async Task Feature_extension_match_is_case_insensitive()
    {
        var diagnostic = Assert.Single(await AnalyzerHarness.AnalyzeAsync(
            ("Login.FEATURE", AnalyzerHarness.Feature("Feature: Sign in")),
            ("roslynsettings.json", SettingsJson.Create(projectPrefix: "WE"))));

        Assert.Equal(GherkinDiagnostics.PrefixDiagnosticId, diagnostic.Id);
    }

    [Fact]
    public async Task Unparseable_feature_file_is_an_error()
    {
        var diagnostics = await AnalyzerHarness.AnalyzeAsync(("Broken.feature", "this is not gherkin"));

        Assert.NotEmpty(diagnostics);
        Assert.All(diagnostics, diagnostic =>
        {
            Assert.Equal(GherkinDiagnostics.ParseDiagnosticId, diagnostic.Id);
            Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
            Assert.Contains("could not be parsed", diagnostic.GetMessage());
        });
    }

    [Fact]
    public async Task Only_the_feature_file_with_an_invalid_title_is_reported()
    {
        var diagnostics = await AnalyzerHarness.AnalyzeAsync(
            ("Valid.feature", AnalyzerHarness.Feature("Feature: [WE] Sign in")),
            ("Invalid.feature", AnalyzerHarness.Feature("Feature: Sign in")),
            ("roslynsettings.json", SettingsJson.Create(projectPrefix: "WE")));

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal(GherkinDiagnostics.PrefixDiagnosticId, diagnostic.Id);
        Assert.EndsWith("Invalid.feature", diagnostic.Location.GetLineSpan().Path.Replace('\\', '/'));
    }

    [Theory]
    [InlineData("{")]
    [InlineData("{ \"projectPrefix\": 1 }")]
    [InlineData("{ \"projectPrefix\": \"\" }")]
    public async Task Invalid_settings_file_is_an_error_and_skips_the_title_check(string settings)
    {
        var diagnostics = await AnalyzerHarness.AnalyzeAsync(
            ("Login.feature", AnalyzerHarness.Feature("Feature: Sign in")),
            ("roslynsettings.json", settings));

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal(GherkinDiagnostics.SettingsDiagnosticId, diagnostic.Id);
        Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
        Assert.EndsWith("roslynsettings.json", diagnostic.Location.GetLineSpan().Path.Replace('\\', '/'));
    }

    [Fact]
    public async Task Unknown_settings_do_not_enable_the_prefix_check()
    {
        var diagnostics = await AnalyzerHarness.AnalyzeAsync(
            ("Login.feature", AnalyzerHarness.Feature("Feature: Sign in")),
            ("roslynsettings.json", "{ \"other\": 1 }"));

        Assert.Empty(diagnostics);
    }

    [Fact]
    public async Task Invalid_settings_are_reported_once_for_every_feature_file()
    {
        var diagnostics = await AnalyzerHarness.AnalyzeAsync(
            ("Login.feature", AnalyzerHarness.Feature("Feature: Sign in")),
            ("Other.feature", AnalyzerHarness.Feature("Feature: Something else")),
            ("roslynsettings.json", "{"));

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal(GherkinDiagnostics.SettingsDiagnosticId, diagnostic.Id);
    }

    [Fact]
    public async Task Closest_settings_file_wins()
    {
        var diagnostics = await AnalyzerHarness.AnalyzeAsync(
            ("roslynsettings.json", SettingsJson.Create(projectPrefix: "LEG")),
            ("Features/roslynsettings.json", SettingsJson.Create(projectPrefix: "WE")),
            ("Features/Login.feature", AnalyzerHarness.Feature("Feature: [WE] Account")),
            ("Login.feature", AnalyzerHarness.Feature("Feature: [LEG] Billing", "[LEG] example")));

        Assert.Empty(diagnostics);
    }

    [Fact]
    public async Task Settings_file_outside_the_feature_directory_is_ignored()
    {
        var diagnostics = await AnalyzerHarness.AnalyzeAsync(
            ("Features/Login.feature", AnalyzerHarness.Feature("Feature: Sign in")),
            ("Other/roslynsettings.json", SettingsJson.Create(projectPrefix: "WE")));

        Assert.Empty(diagnostics);
    }

    [Fact]
    public async Task Prefix_and_endpoint_rules_report_separately()
    {
        var diagnostics = await AnalyzerHarness.AnalyzeAsync(
            ("Login.feature", AnalyzerHarness.Feature("Feature: Sign in")),
            ("roslynsettings.json", SettingsJson.Create(projectPrefix: "WE", serviceNames: ["Account"])));

        Assert.Equal(2, diagnostics.Length);
        Assert.Contains(diagnostics, diagnostic => diagnostic.Id == GherkinDiagnostics.PrefixDiagnosticId);
        Assert.Contains(diagnostics, diagnostic => diagnostic.Id == GherkinDiagnostics.HttpEndpointDiagnosticId);
    }

    [Fact]
    public async Task An_empty_settings_object_does_not_enable_a_check()
    {
        var diagnostics = await AnalyzerHarness.AnalyzeAsync(
            ("Login.feature", AnalyzerHarness.Feature("Feature: Sign in")),
            ("roslynsettings.json", "{}"));

        Assert.Empty(diagnostics);
    }

    [Fact]
    public async Task A_byte_order_mark_and_escaped_prefix_are_accepted()
    {
        var diagnostics = await AnalyzerHarness.AnalyzeAsync(
            ("Login.feature", AnalyzerHarness.Feature("Feature: [WE] Sign in")),
            ("roslynsettings.json", "\uFEFF{ \"projectPrefix\": \"\\tWE\\n\", \"note\": \"a\\\"b\\\\c\\/d\\b\\f\\r\\u0041\" }"));

        Assert.Empty(diagnostics);
    }

    [Fact]
    public async Task A_unicode_prefix_is_trimmed_and_used()
    {
        var diagnostics = await AnalyzerHarness.AnalyzeAsync(
            ("Login.feature", AnalyzerHarness.Feature("Feature: [WE] Sign in")),
            ("roslynsettings.json", "{ \"projectPrefix\": \" \\u0057E \" }"));

        Assert.Empty(diagnostics);
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("true")]
    [InlineData("null")]
    [InlineData("{ \"projectPrefix\" \"WE\" }")]
    [InlineData("{ \"projectPrefix\": \"WE\"")]
    [InlineData("{ \"projectPrefix\": \"WE\" } trailing")]
    [InlineData("{ \"projectPrefix\": \"\\q\" }")]
    [InlineData("{ \"projectPrefix\": \"\\u12\" }")]
    [InlineData("{ \"projectPrefix\": \"\\uZZZZ\" }")]
    [InlineData("{ \"extra\": , \"projectPrefix\": \"WE\" }")]
    [InlineData("{ projectPrefix: \"WE\" }")]
    [InlineData("{ \"projectPrefix\": \"WE\\")]
    [InlineData("{ \"projectPrefix\":")]
    [InlineData("{ \"projectPrefix\": { }")]
    [InlineData("{ \"serviceNames\": [\"Account\" }")]
    [InlineData("{ \"serviceNames\": [\"Account\" \"Billing\"] }")]
    [InlineData("{ \"serviceNames\": { }")]
    [InlineData("{ \"extra\": { \"a\": \"noend } }")]
    public async Task Malformed_settings_json_is_an_error(string settings)
    {
        var diagnostics = await AnalyzerHarness.AnalyzeAsync(
            ("Login.feature", AnalyzerHarness.Feature("Feature: Sign in")),
            ("roslynsettings.json", settings));

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal(GherkinDiagnostics.SettingsDiagnosticId, diagnostic.Id);
        Assert.Contains("roslynsettings.json", diagnostic.GetMessage());
    }

    [Fact]
    public async Task A_control_character_inside_a_string_is_invalid_json()
    {
        var diagnostic = Assert.Single(await AnalyzerHarness.AnalyzeAsync(
            ("Login.feature", AnalyzerHarness.Feature("Feature: Sign in")),
            ("roslynsettings.json", "{ \"projectPrefix\": \"ID\nB\" }")));

        Assert.Equal(GherkinDiagnostics.SettingsDiagnosticId, diagnostic.Id);
    }

    [Fact]
    public async Task A_blank_project_prefix_is_reported_on_the_property()
    {
        const string settings = "{ \"projectPrefix\": \"   \" }";
        var diagnostic = Assert.Single(await AnalyzerHarness.AnalyzeAsync(
            ("Login.feature", AnalyzerHarness.Feature("Feature: Sign in")),
            ("roslynsettings.json", settings)));

        Assert.Equal(GherkinDiagnostics.SettingsDiagnosticId, diagnostic.Id);
        Assert.Contains("projectPrefix must not be empty", diagnostic.GetMessage());
        Assert.Equal("projectPrefix", TextAt(settings, diagnostic));
    }

    [Fact]
    public async Task Unknown_nested_values_do_not_disable_a_valid_prefix()
    {
        const string settings = """
            {
              "flag": true,
              "off": false,
              "n": null,
              "count": -2,
              "extra": { "a": [1, "x"] },
              "projectPrefix": "WE"
            }
            """;
        var diagnostics = await AnalyzerHarness.AnalyzeAsync(
            ("Login.feature", AnalyzerHarness.Feature("Feature: [WE] Sign in")),
            ("roslynsettings.json", settings));

        Assert.Empty(diagnostics);
    }

    [Fact]
    public async Task Settings_file_name_match_is_case_insensitive()
    {
        var diagnostics = await AnalyzerHarness.AnalyzeAsync(
            ("Login.feature", AnalyzerHarness.Feature("Feature: Sign in")),
            ("RoslynSettings.JSON", SettingsJson.Create(projectPrefix: "WE")));

        Assert.Contains(diagnostics, diagnostic => diagnostic.Id == GherkinDiagnostics.PrefixDiagnosticId);
    }

    [Fact]
    public async Task A_settings_directory_applies_when_the_feature_directory_ends_with_it()
    {
        var diagnostics = await AnalyzerHarness.AnalyzeAsync(
            ("src/Features/Login.feature", AnalyzerHarness.Feature("Feature: Sign in")),
            ("Features/roslynsettings.json", SettingsJson.Create(projectPrefix: "WE")));

        Assert.Contains(diagnostics, diagnostic => diagnostic.Id == GherkinDiagnostics.PrefixDiagnosticId);
    }

    [Fact]
    public async Task A_directory_name_that_only_shares_a_suffix_does_not_apply()
    {
        var diagnostics = await AnalyzerHarness.AnalyzeAsync(
            ("MyFeatures/Login.feature", AnalyzerHarness.Feature("Feature: Sign in")),
            ("Features/roslynsettings.json", SettingsJson.Create(projectPrefix: "WE")));

        Assert.Empty(diagnostics);
    }

    [Fact]
    public async Task A_root_settings_file_applies_to_a_root_feature()
    {
        var diagnostics = await AnalyzerHarness.AnalyzeAsync(
            ("/Login.feature", AnalyzerHarness.Feature("Feature: Sign in")),
            ("/roslynsettings.json", SettingsJson.Create(projectPrefix: "WE")));

        Assert.Contains(diagnostics, diagnostic => diagnostic.Id == GherkinDiagnostics.PrefixDiagnosticId);
    }

    [Fact]
    public async Task Both_invalid_properties_are_reported()
    {
        var diagnostics = await AnalyzerHarness.AnalyzeAsync(
            ("Login.feature", AnalyzerHarness.Feature("Feature: Sign in")),
            ("roslynsettings.json", "{ \"projectPrefix\": 1, \"serviceNames\": [] }"));

        Assert.Equal(2, diagnostics.Length);
        Assert.All(diagnostics, diagnostic => Assert.Equal(GherkinDiagnostics.SettingsDiagnosticId, diagnostic.Id));
        Assert.Contains(diagnostics, diagnostic => diagnostic.GetMessage().Contains("projectPrefix must be a string"));
        Assert.Contains(diagnostics, diagnostic => diagnostic.GetMessage().Contains("serviceNames must contain at least one name"));
    }

    [Fact]
    public async Task A_non_string_service_name_is_invalid_json()
    {
        var diagnostic = Assert.Single(await AnalyzerHarness.AnalyzeAsync(
            ("Login.feature", AnalyzerHarness.Feature("Feature: Sign in")),
            ("roslynsettings.json", "{ \"serviceNames\": [1] }")));

        Assert.Equal(GherkinDiagnostics.SettingsDiagnosticId, diagnostic.Id);
        Assert.Contains("serviceNames must be an array of strings", diagnostic.GetMessage());
    }

    [Fact]
    public async Task An_empty_name_in_the_service_list_is_reported_on_the_property()
    {
        const string settings = "{ \"serviceNames\": [\"Account\", \" \"] }";
        var diagnostic = Assert.Single(await AnalyzerHarness.AnalyzeAsync(
            ("Login.feature", AnalyzerHarness.Feature("Feature: Account > SignIn")),
            ("roslynsettings.json", settings)));

        Assert.Equal(GherkinDiagnostics.SettingsDiagnosticId, diagnostic.Id);
        Assert.Contains("serviceNames must not contain an empty name", diagnostic.GetMessage());
        Assert.Equal("serviceNames", TextAt(settings, diagnostic));
        Assert.DoesNotContain(diagnostic.Id, new[] { GherkinDiagnostics.HttpEndpointDiagnosticId });
    }

    [Fact]
    public async Task A_service_name_escape_is_trimmed_before_matching()
    {
        var diagnostics = await AnalyzerHarness.AnalyzeAsync(
            ("Login.feature", AnalyzerHarness.Feature("Feature: Account > SignIn")),
            ("roslynsettings.json", "{ \"serviceNames\": [\"Account\\n\"] }"));

        Assert.Empty(diagnostics);
    }

    [Fact]
    public async Task Unreadable_settings_are_an_error()
    {
        var diagnostics = await AnalyzeWithAsync(
            new InMemoryAdditionalText("Login.feature", Microsoft.CodeAnalysis.Text.SourceText.From(AnalyzerHarness.Feature("Feature: Sign in"))),
            new NullAdditionalText("roslynsettings.json"));

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal(GherkinDiagnostics.SettingsDiagnosticId, diagnostic.Id);
        Assert.Contains("could not be read", diagnostic.GetMessage());
    }

    [Fact]
    public async Task An_unreadable_feature_file_is_a_parse_error()
    {
        var diagnostics = await AnalyzeWithAsync(new NullAdditionalText("Login.feature"));

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal(GherkinDiagnostics.ParseDiagnosticId, diagnostic.Id);
        Assert.Contains("file content is not available", diagnostic.GetMessage());
    }

    [Fact]
    public async Task A_file_without_a_feature_is_a_parse_error()
    {
        var diagnostics = await AnalyzerHarness.AnalyzeAsync(("Empty.feature", "# only a comment\n"));

        Assert.NotEmpty(diagnostics);
        Assert.All(diagnostics, diagnostic => Assert.Equal(GherkinDiagnostics.ParseDiagnosticId, diagnostic.Id));
    }

    private static string TextAt(string content, Diagnostic diagnostic)
    {
        var span = diagnostic.Location.SourceSpan;
        return content.Substring(span.Start, span.Length);
    }

    private static async Task<ImmutableArray<Diagnostic>> AnalyzeWithAsync(params AdditionalText[] files)
    {
        var compilation = CSharpCompilation.Create(
            "FeatureTitleAnalyzerTests",
            [CSharpSyntaxTree.ParseText(string.Empty)],
            options: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        var diagnostics = await compilation.WithAnalyzers(
            ImmutableArray.Create<DiagnosticAnalyzer>(new ProjectPrefixAnalyzer(), new HttpEndpointFeatureTitleAnalyzer()),
            new AnalyzerOptions(files.ToImmutableArray()))
            .GetAnalyzerDiagnosticsAsync();
        return diagnostics
            .Where(diagnostic => diagnostic.Id is GherkinDiagnostics.PrefixDiagnosticId or GherkinDiagnostics.ParseDiagnosticId or GherkinDiagnostics.SettingsDiagnosticId or GherkinDiagnostics.HttpEndpointDiagnosticId)
            .ToImmutableArray();
    }

    private sealed class NullAdditionalText : AdditionalText
    {
        public NullAdditionalText(string path) => Path = path;

        public override string Path { get; }

        public override Microsoft.CodeAnalysis.Text.SourceText? GetText(CancellationToken cancellationToken = default) => null;
    }
}
