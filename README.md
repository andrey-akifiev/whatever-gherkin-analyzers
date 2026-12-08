# Whatever.Gherkin.Analyzers

Roslyn analyzers and code fixes that check Gherkin `.feature` files when a C# project compiles.

The package picks up `**/*.feature` and a project `roslynsettings.json` as additional files. Set `EnableWhateverGherkinAnalyzers` to `false` to skip both.

Diagnostics are build errors. An editor that does not treat `.feature` files as Roslyn documents, including Rider, shows them after a build rather than as live squiggles.

## Install

```xml
<PackageReference Include="Whatever.Gherkin.Analyzers" Version="1.0.10" />
```

## Settings

Put `roslynsettings.json` in the project directory or in a directory that contains the feature files. The closest file applies. The name match is case-insensitive.

```json
{
  "projectPrefix": "WE",
  "serviceNames": ["Account"]
}
```

| Property | Effect when present | Effect when absent |
|---|---|---|
| `projectPrefix` | Feature and Scenario titles must start with `[WE]`. | WEGA001 is skipped. |
| `serviceNames` | The Feature title must contain `Account > SignIn`, optionally followed by ` > more text`. | WEGA004 is skipped. |

A missing file skips both title checks. Invalid JSON, or a present property of the wrong type, is WEGA003. An empty string in `serviceNames` is ignored. The longest service name is matched first, and the name must be a whole token (`Account` does not match `AccountAPI`, `MyAccount`, `Account-API`, or `Account_API`).

## Rules

| ID | When | Rule | Code fix |
|---|---|---|---|
| WEGA001 | `projectPrefix` is set | Feature and Scenario titles start with `[prefix]`. Background and Rule titles are not checked. | Inserts the prefix. |
| WEGA002 | Always, and only from the prefix analyzer | The file is valid Gherkin. Other rules stay quiet when parsing fails, except WEGA015 and WEGA019, which still read pipe tables from the text. | |
| WEGA003 | Settings file is present but invalid | JSON is valid, `projectPrefix` is a string, and `serviceNames` is an array of strings. | |
| WEGA004 | `serviceNames` is set | The Feature title contains `Service > Endpoint` and may continue with ` > text`. | Rewrites the title using the first configured service name. |
| WEGA005 | Always | Each nested keyword is indented two more spaces than its parent. | Sets the indent. |
| WEGA006 | Always | Tags on one Feature, Rule, Scenario, or Examples list are in case-insensitive alphabetical order. | Reorders that list. |
| WEGA007 | Always | Keywords use the capitalization from the Gherkin language. | Replaces the keyword. |
| WEGA008 | Always | The text after a step keyword starts with a capital letter. | Capitalizes the first letter. |
| WEGA009 | Always | When does not appear after Then. And and But after Then are allowed. | Replaces that When with And. |
| WEGA010 | Always | A scenario uses Given, When, and Then at most once each. And and But may repeat. Background is not checked. | Replaces the repeat with And. |
| WEGA011 | Always | A string parameter accepted by a step definition uses double quotes. | Rewrites the quotes. |
| WEGA012 | Always | A Scenario or Scenario Outline has at least one step. | Inserts `Given`. |
| WEGA013 | Always | The first step of a scenario or background is Given, When, or Then. `*` is allowed. | Replaces And or But with Given. |
| WEGA014 | Always | Scenario names are unique in the project. Comparison is case-sensitive. The first name, ordered by file path and then position, is kept. | |
| WEGA015 | Always | A Scenario Outline has an Examples header and at least one row. Every row has the header's cell count. | |
| WEGA016 | Always | `<placeholders>` in the scenario name, steps, step tables, and doc strings are Examples columns, and every column is used. Matching is case-sensitive. | |
| WEGA017 | Always | A tag is not repeated on the same Feature, Rule, Scenario, or Examples list. | Removes the later tag. |
| WEGA018 | Always | A Background contains only Given, And, But, or `*`. | Replaces When or Then with Given. |
| WEGA019 | Always | A step data table is rectangular and no cell is empty. Examples tables are not checked here. | |

Keyword replacements use the feature language. In German, Given is `Angenommen`.

## Layout

| Project | Role |
|---|---|
| `src/Whatever.Gherkin.Analyzers` | Analyzers. This project is not the NuGet package. |
| `src/Whatever.Gherkin.Analyzers.CodeFixes` | Code fixes. `dotnet build` of this project writes `artifacts/packages/Whatever.Gherkin.Analyzers.<version>.nupkg`. |
| `tests/Whatever.Gherkin.Analyzers.Tests` | Unit tests and package-integration tests. |
| `tests/Whatever.Gherkin.Analyzers.Reqnroll` | A project that consumes the package. `Features/SignIn.feature` is a failing sample. |

`AGENTS.md` is the working notes for later changes.

## Tests

```bash
dotnet test tests/Whatever.Gherkin.Analyzers.Tests/Whatever.Gherkin.Analyzers.Tests.csproj --filter "FullyQualifiedName!~PackageIntegration"
```

Package-integration tests use the single `Whatever.Gherkin.Analyzers.*.nupkg` in `artifacts/packages`. Leave only the current package there.
