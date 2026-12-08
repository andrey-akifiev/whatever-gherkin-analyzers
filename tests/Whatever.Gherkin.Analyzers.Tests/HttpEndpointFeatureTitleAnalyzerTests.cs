using Microsoft.CodeAnalysis;

namespace Whatever.Gherkin.Analyzers.Tests;

public class HttpEndpointFeatureTitleAnalyzerTests
{
    [Theory]
    [InlineData("Feature: Account > SignIn")]
    [InlineData("Feature: Account > SignIn > Returns the invoice")]
    [InlineData("Feature: Account > SignIn > Returns the invoice > with more detail")]
    [InlineData("Feature: [WE] Account > SignIn")]
    [InlineData("Feature: [WE]  Account   >   SignIn")]
    [InlineData("Feature: Account > Get Invoice")]
    [InlineData("Feature: Billing API > GetInvoice")]
    public async Task Title_containing_a_known_service_endpoint_is_accepted(string featureLine)
    {
        var diagnostics = await AnalyzerHarness.AnalyzeAsync(
            ("Login.feature", AnalyzerHarness.Feature(featureLine)),
            ("roslynsettings.json", SettingsJson.Create(serviceNames: ["Account", "Billing", "Billing API"])));

        Assert.DoesNotContain(diagnostics, diagnostic => diagnostic.Id == GherkinDiagnostics.HttpEndpointDiagnosticId);
    }

    [Theory]
    [InlineData("Feature: Sign in", "Sign in")]
    [InlineData("Feature: Account", "Account")]
    [InlineData("Feature: Account >", "Account >")]
    [InlineData("Feature: Account > SignIn >", "Account > SignIn >")]
    [InlineData("Feature: account > SignIn", "account > SignIn")]
    [InlineData("Feature: Other > SignIn", "Other > SignIn")]
    public async Task Title_without_a_known_service_endpoint_is_an_error(string featureLine, string title)
    {
        var diagnostic = Assert.Single(await AnalyzerHarness.AnalyzeAsync(
            ("Login.feature", AnalyzerHarness.Feature(featureLine)),
            ("roslynsettings.json", SettingsJson.Create(serviceNames: ["Account", "Billing"]))));

        Assert.Equal(GherkinDiagnostics.HttpEndpointDiagnosticId, diagnostic.Id);
        Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
        Assert.Contains("Feature title '" + title + "' must contain '<ServiceName> > <EndpointName> [> optional text]'", diagnostic.GetMessage());
        Assert.Contains("Account, Billing", diagnostic.GetMessage());
        Assert.Equal("Account", diagnostic.Properties[GherkinDiagnostics.ServiceNameProperty]);
    }

    [Fact]
    public async Task Missing_service_names_are_not_checked()
    {
        var diagnostics = await AnalyzerHarness.AnalyzeAsync(
            ("Login.feature", AnalyzerHarness.Feature("Feature: Sign in")),
            ("roslynsettings.json", SettingsJson.Create(projectPrefix: "WE")));

        Assert.DoesNotContain(diagnostics, diagnostic => diagnostic.Id == GherkinDiagnostics.HttpEndpointDiagnosticId);
    }

    [Fact]
    public async Task No_settings_file_skips_the_endpoint_check()
    {
        var diagnostics = await AnalyzerHarness.AnalyzeAsync(
            ("Login.feature", AnalyzerHarness.Feature("Feature: Sign in")));

        Assert.Empty(diagnostics);
    }

    [Theory]
    [InlineData("{ \"serviceNames\": \"Account\" }")]
    [InlineData("{ \"serviceNames\": [] }")]
    [InlineData("{ \"serviceNames\": [\"\"] }")]
    public async Task Invalid_service_names_are_a_settings_error(string settings)
    {
        var diagnostics = await AnalyzerHarness.AnalyzeAsync(
            ("Login.feature", AnalyzerHarness.Feature("Feature: Sign in")),
            ("roslynsettings.json", settings));

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal(GherkinDiagnostics.SettingsDiagnosticId, diagnostic.Id);
        Assert.Contains("serviceNames", diagnostic.GetMessage());
    }

    [Fact]
    public async Task Closest_service_list_wins()
    {
        var diagnostics = await AnalyzerHarness.AnalyzeAsync(
            ("roslynsettings.json", SettingsJson.Create(serviceNames: ["Legacy"])),
            ("Features/roslynsettings.json", SettingsJson.Create(serviceNames: ["Account"])),
            ("Features/Login.feature", AnalyzerHarness.Feature("Feature: Account > SignIn")),
            ("Login.feature", AnalyzerHarness.Feature("Feature: Legacy > Get")));

        Assert.Empty(diagnostics);
    }

    [Theory]
    [InlineData("Feature: AccountAPI > SignIn")]
    [InlineData("Feature: MyAccount > SignIn")]
    [InlineData("Feature: Account-API > SignIn")]
    [InlineData("Feature: Account_API > SignIn")]
    public async Task A_service_name_must_be_a_whole_token(string featureLine)
    {
        var diagnostic = Assert.Single(await AnalyzerHarness.AnalyzeAsync(
            ("Login.feature", AnalyzerHarness.Feature(featureLine)),
            ("roslynsettings.json", SettingsJson.Create(serviceNames: ["Account", "Account API"]))));

        Assert.Equal(GherkinDiagnostics.HttpEndpointDiagnosticId, diagnostic.Id);
    }

    [Theory]
    [InlineData("Feature: Notes Account > SignIn")]
    [InlineData("Feature: Account API > Get")]
    [InlineData("Feature: Account > Get")]
    public async Task The_longest_matching_service_name_is_accepted(string featureLine)
    {
        var diagnostics = await AnalyzerHarness.AnalyzeAsync(
            ("Login.feature", AnalyzerHarness.Feature(featureLine)),
            ("roslynsettings.json", SettingsJson.Create(serviceNames: ["Account", "Account API"])));

        Assert.DoesNotContain(diagnostics, diagnostic => diagnostic.Id == GherkinDiagnostics.HttpEndpointDiagnosticId);
    }

    [Fact]
    public void An_empty_service_name_is_skipped()
    {
        Assert.False(HttpEndpointTitle.Contains("Sign in", [""]));
        Assert.True(HttpEndpointTitle.Contains("Account > SignIn", ["", "Account"]));
    }
}
