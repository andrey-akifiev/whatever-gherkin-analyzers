using Microsoft.CodeAnalysis;

namespace Whatever.Gherkin.Analyzers;

/// <summary>
/// Diagnostic ids, descriptors, and code-fix property keys for the Gherkin analyzers.
/// </summary>
/// <remarks>
/// <para>
/// WEGA001 runs when <c>roslynsettings.json</c> contains <c>projectPrefix</c>.
/// WEGA004 runs when it contains <c>serviceNames</c>. A missing file or property skips that check.
/// WEGA003 reports a settings file that cannot be read, is not valid JSON, or has a known property of the wrong type.
/// </para>
/// <para>
/// WEGA002 is reported only by <see cref="ProjectPrefixAnalyzer"/>, including when another rule also reads the file.
/// WEGA005 through WEGA019 are always on. WEGA014 is reported at compilation end.
/// </para>
/// <para>
/// Code fixes read <see cref="KeywordProperty"/>, <see cref="IndentProperty"/>, <see cref="InsertAtProperty"/>,
/// <see cref="PrefixProperty"/>, <see cref="ServiceNameProperty"/>, <see cref="SortedTagsProperty"/>, and <see cref="TagSpansProperty"/>.
/// </para>
/// </remarks>
public static class GherkinDiagnostics
{
    /// <summary>Additional file that configures WEGA001 and WEGA004. The file name match is case-insensitive.</summary>
    public const string SettingsFileName = "roslynsettings.json";

    /// <summary>JSON string. The feature and scenario titles must start with <c>[value]</c>.</summary>
    public const string ProjectPrefixSettingName = "projectPrefix";

    /// <summary>JSON array of strings. The feature title must contain one of these service names.</summary>
    public const string ServiceNamesSettingName = "serviceNames";

    /// <summary>Code-fix property. The <c>[prefix]</c> token to insert.</summary>
    public const string PrefixProperty = "prefix";

    /// <summary>Code-fix property. The service name used to rewrite a feature title.</summary>
    public const string ServiceNameProperty = "serviceName";

    /// <summary>Feature and scenario titles must start with the project prefix.</summary>
    public const string PrefixDiagnosticId = "WEGA001";

    /// <summary>The feature file is not valid Gherkin. Reported only by <see cref="ProjectPrefixAnalyzer"/>.</summary>
    public const string ParseDiagnosticId = "WEGA002";

    /// <summary><c>roslynsettings.json</c> is unreadable, is not valid JSON, or a known property has the wrong type. A missing file is not an error.</summary>
    public const string SettingsDiagnosticId = "WEGA003";

    /// <summary>The feature title must contain <c>ServiceName &gt; EndpointName</c>.</summary>
    public const string HttpEndpointDiagnosticId = "WEGA004";

    /// <summary>Each nested Gherkin keyword is indented two more spaces than its parent.</summary>
    public const string IndentationDiagnosticId = "WEGA005";

    /// <summary>Code-fix property. The number of leading spaces the line should have.</summary>
    public const string IndentProperty = "indent";

    /// <summary>Tags on one element must be in case-insensitive alphabetical order.</summary>
    public const string TagOrderDiagnosticId = "WEGA006";

    /// <summary>Code-fix property. Sorted tag tokens, one per line.</summary>
    public const string SortedTagsProperty = "sortedTags";

    /// <summary>Code-fix property. Tag spans as <c>start:length</c> pairs separated by commas.</summary>
    public const string TagSpansProperty = "tagSpans";

    /// <summary>Keywords use the capitalization from the Gherkin language.</summary>
    public const string KeywordCapitalizationDiagnosticId = "WEGA007";

    /// <summary>Step text after a step keyword starts with a capital letter.</summary>
    public const string StepTextCapitalizationDiagnosticId = "WEGA008";

    /// <summary>A When step cannot follow a Then step. And and But after Then are allowed.</summary>
    public const string WhenAfterThenDiagnosticId = "WEGA009";

    /// <summary>Given, When, and Then each appear at most once in a scenario. And and But may repeat.</summary>
    public const string RepeatedStepKeywordDiagnosticId = "WEGA010";

    /// <summary>String parameters accepted by a step definition use double quotes.</summary>
    public const string StepParameterQuoteDiagnosticId = "WEGA011";

    /// <summary>A Scenario or Scenario Outline contains at least one step.</summary>
    public const string EmptyScenarioDiagnosticId = "WEGA012";

    /// <summary>The first step of a scenario or background is Given, When, or Then.</summary>
    public const string FirstStepKeywordDiagnosticId = "WEGA013";

    /// <summary>Scenario names are unique across the feature files in the project. Comparison is case-sensitive.</summary>
    public const string DuplicateScenarioNameDiagnosticId = "WEGA014";

    /// <summary>A Scenario Outline has an Examples header and at least one row of the same width.</summary>
    public const string ScenarioOutlineExamplesDiagnosticId = "WEGA015";

    /// <summary>Placeholders match Examples columns. A placeholder in the scenario name counts as a use.</summary>
    public const string ExamplesPlaceholderDiagnosticId = "WEGA016";

    /// <summary>A tag is not repeated on the same Feature, Rule, Scenario, or Examples list.</summary>
    public const string DuplicateTagDiagnosticId = "WEGA017";

    /// <summary>A Background does not contain When or Then.</summary>
    public const string BackgroundStepDiagnosticId = "WEGA018";

    /// <summary>A step data table is rectangular and has no empty cells.</summary>
    public const string DataTableShapeDiagnosticId = "WEGA019";

    /// <summary>Code-fix property. The replacement keyword, without a trailing space.</summary>
    public const string KeywordProperty = "keyword";

    /// <summary>Code-fix property. Zero-based line index after which WEGA012 inserts a step.</summary>
    public const string InsertAtProperty = "insertAt";

    private const string Category = "Gherkin";

    public static readonly DiagnosticDescriptor TitleMustStartWithProjectPrefix = new(
        PrefixDiagnosticId,
        title: "Feature and scenario titles must start with the project prefix",
        messageFormat: "{0} '{1}' must start with '{2}'",
        Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "When roslynsettings.json sets projectPrefix, Gherkin Feature and Scenario titles must start with [projectPrefix].");

    public static readonly DiagnosticDescriptor FileCouldNotBeParsed = new(
        ParseDiagnosticId,
        title: "Feature file could not be parsed",
        messageFormat: "Feature file could not be parsed: {0}",
        Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "The feature file must be valid Gherkin so its Feature title can be checked.");

    public static readonly DiagnosticDescriptor SettingsInvalid = new(
        SettingsDiagnosticId,
        title: "Roslyn settings are invalid",
        messageFormat: "roslynsettings.json is invalid: {0}",
        Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "roslynsettings.json must be valid JSON. projectPrefix is a string and serviceNames is an array of strings.");

    public static readonly DiagnosticDescriptor HttpEndpointFeatureTitle = new(
        HttpEndpointDiagnosticId,
        title: "Feature title must name an HTTP endpoint",
        messageFormat: "Feature title '{0}' must contain '<ServiceName> > <EndpointName> [> optional text]' using one of: {1}",
        Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "When roslynsettings.json sets serviceNames, a Gherkin Feature title must contain '<ServiceName> > <EndpointName>' and may continue with ' > optional text'.");

    public static readonly DiagnosticDescriptor IncorrectIndentation = new(
        IndentationDiagnosticId,
        title: "Gherkin indentation must use two spaces per level",
        messageFormat: "{0} is indented by {1} spaces; expected {2}",
        Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "Feature starts at column 0. Each nested keyword is indented two more spaces: rules, backgrounds, and scenarios under their parent, steps and examples under a scenario, and tables and doc strings under the step or examples block.");

    public static readonly DiagnosticDescriptor TagsMustBeAlphabetical = new(
        TagOrderDiagnosticId,
        title: "Tags must be in alphabetical order",
        messageFormat: "Tags {0} must be in alphabetical order",
        Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "Tags on a Feature, Rule, Scenario, or Examples block are compared case-insensitively and must be in alphabetical order.");

    public static readonly DiagnosticDescriptor KeywordMustBeCapitalized = new(
        KeywordCapitalizationDiagnosticId,
        title: "Gherkin keywords must start with a capital letter",
        messageFormat: "Keyword '{0}' must be written as '{1}'",
        Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "Feature, Rule, Background, Scenario, Examples, and step keywords such as Given, When, Then, And, and But use the capitalization from the Gherkin language.");

    public static readonly DiagnosticDescriptor StepTextMustStartWithCapitalLetter = new(
        StepTextCapitalizationDiagnosticId,
        title: "Step text must start with a capital letter",
        messageFormat: "Step text '{0}' must start with a capital letter",
        Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "The text after a step keyword such as Given, When, Then, And, or But must start with a capital letter.");

    public static readonly DiagnosticDescriptor WhenMustNotFollowThen = new(
        WhenAfterThenDiagnosticId,
        title: "When step must not come after Then",
        messageFormat: "When step '{0}' must not come after a Then step",
        Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "In a scenario or background, a When step cannot appear after a Then step. And continues the Then step.");

    public static readonly DiagnosticDescriptor StepKeywordMustNotBeRepeated = new(
        RepeatedStepKeywordDiagnosticId,
        title: "Given, When, and Then can be used only once in a scenario",
        messageFormat: "Keyword '{0}' can be used only once in a scenario",
        Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "A Scenario or Scenario Outline may contain each of Given, When, and Then only once. Further copies are written as And. And and But may be repeated.");

    public static readonly DiagnosticDescriptor StringParameterMustUseDoubleQuotes = new(
        StepParameterQuoteDiagnosticId,
        title: "String parameters must use double quotes",
        messageFormat: "String parameter {0} must use double quotes",
        Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "A string parameter accepted by a step definition is written with double quotes. Single quotes are not allowed.");

    public static readonly DiagnosticDescriptor ScenarioMustContainAStep = new(
        EmptyScenarioDiagnosticId,
        title: "Scenario must contain a step",
        messageFormat: "Scenario '{0}' must contain a step",
        Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "A Scenario or Scenario Outline must contain at least one step.");

    public static readonly DiagnosticDescriptor FirstStepMustBeGivenWhenOrThen = new(
        FirstStepKeywordDiagnosticId,
        title: "The first step must be Given, When, or Then",
        messageFormat: "Keyword '{0}' cannot be the first step in a {1}",
        Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "The first step of a scenario or background is Given, When, or Then. And and But cannot open the block.");

    public static readonly DiagnosticDescriptor ScenarioNameMustBeUnique = new(
        DuplicateScenarioNameDiagnosticId,
        title: "Scenario names must be unique",
        messageFormat: "Scenario name '{0}' is already used",
        Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "Scenario and Scenario Outline names are unique within a feature and across the feature files in the project.",
        customTags: new[] { "CompilationEnd" });

    public static readonly DiagnosticDescriptor ScenarioOutlineExamplesMustBeComplete = new(
        ScenarioOutlineExamplesDiagnosticId,
        title: "Scenario Outline must have a complete Examples table",
        messageFormat: "{0}",
        Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "A Scenario Outline has an Examples table with a header and at least one row. Every row has the same number of cells as the header.");

    public static readonly DiagnosticDescriptor ExamplesPlaceholderMustMatchColumn = new(
        ExamplesPlaceholderDiagnosticId,
        title: "Examples placeholders must match the table columns",
        messageFormat: "{0}",
        Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "A <placeholder> in a scenario name, step, table, or doc string must be an Examples column, and every column must be used. The scenario name may use a column.");

    public static readonly DiagnosticDescriptor TagMustNotBeDuplicated = new(
        DuplicateTagDiagnosticId,
        title: "Tags must not be duplicated",
        messageFormat: "Tag '{0}' is duplicated",
        Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "A tag list on a Feature, Rule, Scenario, or Examples block contains each tag once.");

    public static readonly DiagnosticDescriptor BackgroundStepMustBeContext = new(
        BackgroundStepDiagnosticId,
        title: "Background steps must be Given, And, or But",
        messageFormat: "Keyword '{0}' cannot be used in a Background",
        Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "A Background contains context steps. When and Then belong in a scenario.");

    public static readonly DiagnosticDescriptor DataTableMustBeRectangular = new(
        DataTableShapeDiagnosticId,
        title: "A step data table must be rectangular",
        messageFormat: "{0}",
        Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "Every row of a step data table has the same number of cells as the first row, and no cell is empty.");

    /// <summary>Returns the title prefix token, for example <c>[WE]</c>.</summary>
    public static string FormatPrefix(string projectPrefix) => "[" + projectPrefix + "]";
}
