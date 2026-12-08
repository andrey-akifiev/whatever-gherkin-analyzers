using System.Diagnostics;
using System.IO.Compression;
using System.Reflection;

namespace Whatever.Gherkin.Analyzers.Tests;

public class PackageIntegrationTests
{
    [Fact]
    public void Package_contains_the_analyzer_gherkin_parser_and_build_targets()
    {
        using var archive = ZipFile.OpenRead(RepositoryPaths.AnalyzerPackage);
        var names = archive.Entries
            .Select(entry => entry.FullName.Replace('\\', '/'))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        Assert.Contains("analyzers/dotnet/cs/Whatever.Gherkin.Analyzers.dll", names);
        Assert.Contains("analyzers/dotnet/cs/Whatever.Gherkin.Analyzers.CodeFixes.dll", names);
        Assert.Contains("analyzers/dotnet/cs/Gherkin.dll", names);
        Assert.Contains("analyzers/dotnet/cs/Cucumber.Messages.dll", names);
        Assert.Contains("build/Whatever.Gherkin.Analyzers.targets", names);
    }

    [Fact]
    public async Task Build_succeeds_when_roslynsettings_does_not_enable_a_check()
    {
        var result = await BuildConsumerAsync(Feature("Feature: Sign in"));

        Assert.DoesNotContain("AD0001", result.Output);
        Assert.DoesNotContain("WEGA001", result.Output);
        Assert.DoesNotContain("WEGA004", result.Output);
        Assert.DoesNotContain("WEGA005", result.Output);
        Assert.DoesNotContain("WEGA006", result.Output);
        Assert.DoesNotContain("WEGA007", result.Output);
        Assert.DoesNotContain("WEGA008", result.Output);
        Assert.DoesNotContain("WEGA009", result.Output);
        Assert.DoesNotContain("WEGA010", result.Output);
        Assert.DoesNotContain("WEGA011", result.Output);
        Assert.DoesNotContain("WEGA012", result.Output);
        Assert.DoesNotContain("WEGA013", result.Output);
        Assert.DoesNotContain("WEGA014", result.Output);
        Assert.DoesNotContain("WEGA015", result.Output);
        Assert.DoesNotContain("WEGA016", result.Output);
        Assert.DoesNotContain("WEGA017", result.Output);
        Assert.DoesNotContain("WEGA018", result.Output);
        Assert.DoesNotContain("WEGA019", result.Output);
        Assert.True(result.ExitCode == 0, result.Output);
    }

    [Fact]
    public async Task Build_fails_when_feature_title_does_not_start_with_the_project_prefix()
    {
        var result = await BuildConsumerAsync(
            Feature("Feature: Sign in"),
            settingsJson: SettingsJson.Create(projectPrefix: "WE"));

        Assert.DoesNotContain("AD0001", result.Output);
        Assert.Contains("error WEGA001", result.Output);
        Assert.Contains("must start with '[WE]'", result.Output);
        Assert.DoesNotContain("WEGA004", result.Output);
        Assert.Contains("1 Error(s)", result.Output);
        Assert.NotEqual(0, result.ExitCode);
    }

    [Fact]
    public async Task Build_fails_when_the_title_does_not_name_a_known_service_endpoint()
    {
        var result = await BuildConsumerAsync(
            Feature("Feature: [WE] Sign in"),
            settingsJson: SettingsJson.Create(serviceNames: ["Account"]));

        Assert.DoesNotContain("AD0001", result.Output);
        Assert.Contains("error WEGA004", result.Output);
        Assert.DoesNotContain("WEGA001", result.Output);
        Assert.Contains("1 Error(s)", result.Output);
        Assert.NotEqual(0, result.ExitCode);
    }

    [Fact]
    public async Task Build_succeeds_when_the_title_satisfies_both_settings()
    {
        var result = await BuildConsumerAsync(
            Feature("Feature: [WE] Account > SignIn > Returns the invoice"),
            settingsJson: SettingsJson.Create(projectPrefix: "WE", serviceNames: ["Account"]));

        Assert.DoesNotContain("AD0001", result.Output);
        Assert.DoesNotContain("WEGA001", result.Output);
        Assert.DoesNotContain("WEGA002", result.Output);
        Assert.DoesNotContain("WEGA003", result.Output);
        Assert.DoesNotContain("WEGA004", result.Output);
        Assert.DoesNotContain("WEGA005", result.Output);
        Assert.DoesNotContain("WEGA006", result.Output);
        Assert.DoesNotContain("WEGA007", result.Output);
        Assert.DoesNotContain("WEGA008", result.Output);
        Assert.DoesNotContain("WEGA009", result.Output);
        Assert.DoesNotContain("WEGA010", result.Output);
        Assert.DoesNotContain("WEGA011", result.Output);
        Assert.DoesNotContain("WEGA012", result.Output);
        Assert.DoesNotContain("WEGA013", result.Output);
        Assert.DoesNotContain("WEGA014", result.Output);
        Assert.DoesNotContain("WEGA015", result.Output);
        Assert.DoesNotContain("WEGA016", result.Output);
        Assert.DoesNotContain("WEGA017", result.Output);
        Assert.DoesNotContain("WEGA018", result.Output);
        Assert.DoesNotContain("WEGA019", result.Output);
        Assert.True(result.ExitCode == 0, result.Output);
    }

    [Fact]
    public async Task Feature_file_already_listed_as_an_additional_file_is_reported_once()
    {
        var result = await BuildConsumerAsync(
            Feature("Feature: Sign in"),
            settingsJson: SettingsJson.Create(projectPrefix: "WE"),
            extraProjectXml: """
                <ItemGroup>
                  <AdditionalFiles Include="Login.feature" />
                </ItemGroup>
                """);

        Assert.DoesNotContain("AD0001", result.Output);
        Assert.Contains("error WEGA001", result.Output);
        Assert.Contains("1 Error(s)", result.Output);
        Assert.NotEqual(0, result.ExitCode);
    }

    private static string Feature(string featureLine) =>
        featureLine + "\n  Scenario: [WE] example\n    Given Something happens\n";

    private static async Task<(int ExitCode, string Output)> BuildConsumerAsync(
        string featureContent,
        string? extraProjectXml = null,
        string? settingsJson = null)
    {
        var packagePath = RepositoryPaths.AnalyzerPackage;
        var version = Path.GetFileNameWithoutExtension(packagePath)["Whatever.Gherkin.Analyzers.".Length..];
        var work = Path.Combine(RepositoryPaths.Root, "artifacts", "integration", Guid.NewGuid().ToString("N"));
        var feed = Path.Combine(work, "feed");
        var project = Path.Combine(work, "Consumer");
        Directory.CreateDirectory(feed);
        Directory.CreateDirectory(project);
        File.Copy(packagePath, Path.Combine(feed, Path.GetFileName(packagePath)));

        try
        {
            await File.WriteAllTextAsync(Path.Combine(project, "nuget.config"), NugetConfig(feed));
            await File.WriteAllTextAsync(Path.Combine(project, "Consumer.csproj"), ConsumerProject(version, extraProjectXml));
            await File.WriteAllTextAsync(Path.Combine(project, "Class1.cs"), "namespace Consumer;\npublic class Class1 {}\n");
            await File.WriteAllTextAsync(Path.Combine(project, "Login.feature"), featureContent);
            if (settingsJson is not null)
            {
                await File.WriteAllTextAsync(Path.Combine(project, "roslynsettings.json"), settingsJson);
            }

            var packageCache = Path.Combine(RepositoryPaths.Root, "artifacts", "nuget-packages", "whatever.gherkin.analyzers");
            if (Directory.Exists(packageCache))
            {
                Directory.Delete(packageCache, recursive: true);
            }

            return await RunDotnetAsync("build --nologo", project);
        }
        finally
        {
            if (Directory.Exists(work))
            {
                Directory.Delete(work, recursive: true);
            }
        }
    }

    private static string NugetConfig(string feed)
    {
        var feedUri = new Uri(feed).AbsoluteUri;
        return $"""
            <?xml version="1.0" encoding="utf-8"?>
            <configuration>
              <packageSources>
                <clear />
                <add key="local" value="{feedUri}" />
              </packageSources>
              <fallbackPackageFolders>
                <clear />
              </fallbackPackageFolders>
            </configuration>
            """;
    }

    private static string ConsumerProject(string version, string? extraProjectXml) =>
        $"""
        <Project Sdk="Microsoft.NET.Sdk">
          <PropertyGroup>
            <TargetFramework>net10.0</TargetFramework>
            <Nullable>enable</Nullable>
            <ImplicitUsings>enable</ImplicitUsings>
          </PropertyGroup>
          <ItemGroup>
            <PackageReference Include="Whatever.Gherkin.Analyzers" Version="{version}" />
          </ItemGroup>
          {extraProjectXml}
        </Project>
        """;

    private static async Task<(int ExitCode, string Output)> RunDotnetAsync(string arguments, string workingDirectory)
    {
        var startInfo = new ProcessStartInfo("dotnet", arguments)
        {
            WorkingDirectory = workingDirectory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        startInfo.Environment["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1";
        startInfo.Environment["DOTNET_NOLOGO"] = "1";
        startInfo.Environment["NUGET_PACKAGES"] = Path.Combine(RepositoryPaths.Root, "artifacts", "nuget-packages");

        using var process = Process.Start(startInfo) ?? throw new InvalidOperationException("Failed to start dotnet.");
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(TimeSpan.FromMinutes(3)))
        {
            process.Kill(entireProcessTree: true);
            throw new TimeoutException($"dotnet {arguments} timed out.{Environment.NewLine}{await stdout}{Environment.NewLine}{await stderr}");
        }

        var output = (await stdout) + (await stderr);
        return (process.ExitCode, output);
    }

    private static class RepositoryPaths
    {
        public static string Root { get; } = Assembly.GetExecutingAssembly()
            .GetCustomAttributes<AssemblyMetadataAttribute>()
            .Single(attribute => attribute.Key == "RepositoryRoot")
            .Value ?? throw new InvalidOperationException("RepositoryRoot metadata is missing.");

        public static string AnalyzerPackage { get; } = Directory
            .EnumerateFiles(Path.Combine(Root, "artifacts", "packages"), "Whatever.Gherkin.Analyzers.*.nupkg")
            .Single(path => !path.EndsWith(".snupkg", StringComparison.OrdinalIgnoreCase));
    }
}
