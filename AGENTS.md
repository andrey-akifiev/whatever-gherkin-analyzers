# Whatever.Gherkin.Analyzers

Roslyn analyzer package for Gherkin `.feature` files. Read `README.md` for the rule table. This file is how to change the code without undoing its constraints.

## Projects

- `src/Whatever.Gherkin.Analyzers` targets `netstandard2.0`. It is not packable. Its package id is `Whatever.Gherkin.Analyzers.Analyzer` so it does not collide with the NuGet package.
- `src/Whatever.Gherkin.Analyzers.CodeFixes` produces `artifacts/packages/Whatever.Gherkin.Analyzers.<version>.nupkg`. The package contains both assemblies, Gherkin, Cucumber.Messages, and `build/Whatever.Gherkin.Analyzers.targets`.
- Tests are xUnit on `net10.0`. `AssemblyMetadata.RepositoryRoot` is the repo root.
- `tests/Whatever.Gherkin.Analyzers.Reqnroll` references the package, not the projects. `Features/SignIn.feature` is an intentional failing sample. Do not edit it, and do not treat `dotnet test` of that project as a green build.

## Shipping

- NuGet versions are immutable. Bump `Version` in the code-fix project and the Reqnroll `PackageReference` when a consumer should pick up a new DLL.
- `RepositoryPaths.AnalyzerPackage` calls `Single()` on `artifacts/packages/Whatever.Gherkin.Analyzers.*.nupkg`. Delete the previous nupkg after the new one exists. Do not delete `~/.nuget/packages`.
- Integration tests set `NUGET_PACKAGES` to `artifacts/nuget-packages` and delete only `artifacts/nuget-packages/whatever.gherkin.analyzers` before restore.
- The missing-readme warning is addressed by packing `README.md`. Do not add a second readme.
- Do not build a Rider plugin, language server, or file watcher. Diagnostics are build errors.

## Adding a rule

1. Add the id, descriptor, and any code-fix property to `GherkinDiagnostics`. Document the id there.
2. Add a row to `AnalyzerReleases.Unshipped.md`. The release tracker compares ids in `SupportedDiagnostics` with that file. WEGA014's descriptor needs the `CompilationEnd` custom tag because it is reported from a compilation-end action.
3. Add one analyzer class. Copy the additional-file gate: `.feature`, then `GherkinFeatureReader.Read`. Do not add a shared feature walker. Each existing analyzer walks only the children it checks.
4. Report WEGA002 only from `ProjectPrefixAnalyzer`. Other analyzers return when `Feature` is null, except WEGA015 and WEGA019, which still call `GherkinTables.Scan`.
5. Add a code fix only when the edit is unambiguous. Use `GherkinDocumentEditor.ApplyAsync`. There is no `AdditionalDocument.WithText` in Microsoft.CodeAnalysis 4.14.
6. Mention the rule in the comment at the top of `Whatever.Gherkin.Analyzers.targets` and in `README.md`.
7. Test the analyzer on its own. `AnalyzerHarness` registers only the prefix and HTTP-title analyzers and fails on any other id. Use `AnalyzerProbe` for a new rule.

## Facts the parser does not make obvious

- Gherkin 43.1.0. `Step.Keyword` includes a trailing space (`"Given "`). Structural keywords do not. A keyword span uses the trimmed token.
- `*` is `StepKeywordType.Unknown`. And and But are `Conjunction`. Given, When, and Then are Context, Action, and Outcome.
- `GherkinDialects.Given` is the first Given keyword that contains a letter. English is `Given`. German is `Angenommen`. Unknown `# language:` values fall back to English. A feature with an unknown language fails to parse, so a parsed feature never has an unknown language.
- An Examples table with a header and no rows parses. A Scenario Outline with no Examples parses. A jagged pipe table does not parse (`inconsistent cell count within the table`), so cell-count checks scan the raw text.
- Parser cell values are trimmed. An empty cell value is `""`.
- A scenario description keeps its indentation and has no leading newline. `GherkinLocations.DescriptionLineCount` is the number of lines. WEGA012 inserts the step after the title plus those lines.
- Background has no `Tags`.
- `Scenario Template` is an outline. `Scenarios` is an Examples keyword. `Scenarios:` must not match the scenario keyword `Scenario`; `GherkinDialects` requires a non-letter after a keyword prefix.
- `netstandard2.0` has no `IsExternalInit`. Use a tuple or a struct, not a record.
- Settings JSON is parsed by hand. There is no `System.Text.Json` in the analyzer.
- The settings file whose directory is the feature directory, a parent, or a path-boundary suffix of the feature directory applies. A longer directory wins. `Features/roslynsettings.json` applies to `src/Features/Login.feature` and does not apply to `MyFeatures/Login.feature`.

## Rule behavior that is easy to regress

- WEGA009 allows Given, When, Then in that order, and allows And or But after Then. A later When is still reported.
- WEGA010 does not check Background. Conjunction and `*` may repeat.
- WEGA011 reads step definitions from the compilation. `{string}` and a regex capture wrapped in quotes are string parameters. `{int}` and `{word}` are not. A step with no matching definition is left alone. The most specific pattern wins, so a literal apostrophe in `user's` is not a parameter.
- WEGA014 compares names with ordinal comparison. The kept scenario is the first by path (`OrdinalIgnoreCase`) and then span start.
- WEGA016 counts placeholders in the scenario name, step text, step data-table cells, and doc-string content. It does not scan the description or Examples cell values. A placeholder is an error when any Examples header lacks that column. An unused column is reported per table. Skip the check when the outline has no header; WEGA015 covers a missing table.
- WEGA017 compares tags with `OrdinalIgnoreCase`. The same tag on a feature and on a scenario is two lists.
- WEGA018 reports every When or Then in a Background. A scenario When is not WEGA018.
- WEGA019 uses the first row as the width and does not flag that row for width. Empty cells on the first row are flagged. Empty Examples cells are not WEGA019.

## Checks

```bash
dotnet test tests/Whatever.Gherkin.Analyzers.Tests/Whatever.Gherkin.Analyzers.Tests.csproj --filter "FullyQualifiedName!~PackageIntegration"
```

Run the `PackageIntegration` filter only after one current nupkg is in `artifacts/packages`. Do not commit unless asked.
