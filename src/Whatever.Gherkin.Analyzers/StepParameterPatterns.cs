using System.Collections.Immutable;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Whatever.Gherkin.Analyzers;

/// <summary>
/// Reads Given, When, Then, and StepDefinition expressions and matches a step to the definition that accepts its parameters.
/// </summary>
internal static class StepParameterPatterns
{
    private const string QuotedString = @"(""(?:\\.|[^""\\])*""|'(?:\\.|[^'\\])*')";

    private static readonly Regex ParameterPlaceholder = new(@"{\w*}", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    private static readonly Regex CommonRegexStepDefPatterns = new(@"(\([^\)]+[\*\+]\)|\.\*)", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    private static readonly Regex ExtendedRegexStepDefPatterns = new(@"(\\\.|\\d\+)", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    private static readonly HashSet<string> StepAttributeNames = new(StringComparer.Ordinal)
    {
        "Given",
        "When",
        "Then",
        "StepDefinition",
        "GivenAttribute",
        "WhenAttribute",
        "ThenAttribute",
        "StepDefinitionAttribute",
    };

    internal sealed class CompiledPattern
    {
        public CompiledPattern(Regex regex, int specificity, int[] stringGroups)
        {
            Regex = regex;
            Specificity = specificity;
            StringGroups = stringGroups;
        }

        public Regex Regex { get; }

        public int Specificity { get; }

        public int[] StringGroups { get; }
    }

    internal readonly struct StepMatch
    {
        public StepMatch(CompiledPattern pattern, Match match)
        {
            Pattern = pattern;
            Match = match;
        }

        public CompiledPattern Pattern { get; }

        public Match Match { get; }
    }

    public static ImmutableArray<CompiledPattern> Collect(Compilation compilation)
    {
        var patterns = ImmutableArray.CreateBuilder<CompiledPattern>();
        foreach (var tree in compilation.SyntaxTrees)
        {
            foreach (var attribute in tree.GetRoot().DescendantNodes().OfType<AttributeSyntax>())
            {
                if (!StepAttributeNames.Contains(AttributeName(attribute))
                    || attribute.ArgumentList is not { Arguments.Count: > 0 } arguments)
                {
                    continue;
                }

                foreach (var argument in arguments.Arguments)
                {
                    if (argument.Expression is not LiteralExpressionSyntax { Token.Value: string expression }
                        || expression.Length == 0)
                    {
                        continue;
                    }

                    if (TryCompile(expression, out var pattern))
                    {
                        patterns.Add(pattern);
                    }

                    break;
                }
            }
        }

        return patterns.ToImmutable();
    }

    public static bool TryMatch(ImmutableArray<CompiledPattern> patterns, string stepText, out StepMatch match)
    {
        match = default;
        CompiledPattern? bestPattern = null;
        Match? bestMatch = null;
        foreach (var pattern in patterns)
        {
            Match candidate;
            try
            {
                candidate = pattern.Regex.Match(stepText);
            }
            catch (RegexMatchTimeoutException)
            {
                continue;
            }

            if (!candidate.Success)
            {
                continue;
            }

            if (bestPattern is null || pattern.Specificity > bestPattern.Specificity)
            {
                bestPattern = pattern;
                bestMatch = candidate;
            }
        }

        if (bestPattern is null || bestMatch is null)
        {
            return false;
        }

        match = new StepMatch(bestPattern, bestMatch);
        return true;
    }

    private static bool TryCompile(string expression, out CompiledPattern pattern)
    {
        try
        {
            return IsRegex(expression)
                ? TryCompileRegex(expression, out pattern)
                : TryCompileCucumber(expression, out pattern);
        }
        catch (ArgumentException)
        {
            pattern = null!;
            return false;
        }
        catch (RegexMatchTimeoutException)
        {
            pattern = null!;
            return false;
        }
    }

    private static bool IsRegex(string expression)
    {
        if (expression.StartsWith("^", StringComparison.Ordinal) || expression.EndsWith("$", StringComparison.Ordinal))
        {
            return true;
        }

        if (ParameterPlaceholder.IsMatch(expression))
        {
            return false;
        }

        return CommonRegexStepDefPatterns.IsMatch(expression) || ExtendedRegexStepDefPatterns.IsMatch(expression);
    }

    private static bool TryCompileCucumber(string expression, out CompiledPattern pattern)
    {
        var compiler = new CucumberCompiler(expression);
        compiler.ParseUntil(stopAtParen: false);
        pattern = new CompiledPattern(
            new Regex(@"\A" + compiler.Pattern + @"\z", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1)),
            compiler.Specificity,
            compiler.StringGroups);
        return true;
    }

    private static bool TryCompileRegex(string expression, out CompiledPattern pattern)
    {
        var output = new StringBuilder();
        var stringGroups = new List<int>();
        var nextGroup = 1;
        var specificity = 0;
        var index = 0;
        while (index < expression.Length)
        {
            var current = expression[index];
            if (current == '\\' && index + 1 < expression.Length)
            {
                output.Append(current);
                output.Append(expression[index + 1]);
                specificity++;
                index += 2;
                continue;
            }

            if (current is '\'' or '"' && TryReadQuotedCapture(expression, index, current, out var inner, out var end))
            {
                stringGroups.Add(nextGroup);
                nextGroup += 1 + CountCapturingGroups(inner);
                output.Append('(');
                output.Append(current);
                output.Append("(?:");
                output.Append(inner);
                output.Append(')');
                output.Append(current);
                output.Append(')');
                specificity += 2;
                index = end + 1;
                continue;
            }

            output.Append(current);
            if (current == '(' && !(index + 1 < expression.Length && expression[index + 1] == '?'))
            {
                nextGroup++;
            }
            else if (current is not ('*' or '+' or '?' or '.' or '[' or ']' or '(' or ')' or '|' or '^' or '$' or '{' or '}'))
            {
                specificity++;
            }

            index++;
        }

        pattern = new CompiledPattern(
            new Regex(output.ToString(), RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1)),
            specificity,
            stringGroups.ToArray());
        return true;
    }

    private static bool TryReadQuotedCapture(string expression, int quoteIndex, char quote, out string inner, out int end)
    {
        inner = string.Empty;
        end = quoteIndex;
        var open = quoteIndex + 1;
        if (open >= expression.Length || expression[open] != '(' || (open + 1 < expression.Length && expression[open + 1] == '?'))
        {
            return false;
        }

        var depth = 0;
        for (var index = open; index < expression.Length; index++)
        {
            if (expression[index] == '\\')
            {
                index++;
                continue;
            }

            if (expression[index] == '(')
            {
                depth++;
            }
            else if (expression[index] == ')')
            {
                depth--;
                if (depth == 0)
                {
                    if (index + 1 < expression.Length && expression[index + 1] == quote)
                    {
                        inner = expression.Substring(open + 1, index - open - 1);
                        end = index + 1;
                        return true;
                    }

                    return false;
                }
            }
        }

        return false;
    }

    private static int CountCapturingGroups(string pattern)
    {
        var count = 0;
        for (var index = 0; index < pattern.Length; index++)
        {
            if (pattern[index] == '\\')
            {
                index++;
                continue;
            }

            if (pattern[index] == '(' && !(index + 1 < pattern.Length && pattern[index + 1] == '?'))
            {
                count++;
            }
        }

        return count;
    }

    private static string AttributeName(AttributeSyntax attribute)
    {
        var name = attribute.Name.ToString();
        var separator = name.LastIndexOf('.');
        return separator < 0 ? name : name.Substring(separator + 1);
    }

    private sealed class CucumberCompiler
    {
        private readonly string _expression;
        private readonly StringBuilder _pattern = new();
        private readonly List<int> _stringGroups = new();
        private int _index;
        private int _nextGroup = 1;

        public CucumberCompiler(string expression)
        {
            _expression = expression;
        }

        public string Pattern => _pattern.ToString();

        public int Specificity { get; private set; }

        public int[] StringGroups => _stringGroups.ToArray();

        public void ParseUntil(bool stopAtParen)
        {
            var literal = new StringBuilder();
            while (_index < _expression.Length)
            {
                var current = _expression[_index];
                if (current == '\\' && _index + 1 < _expression.Length)
                {
                    literal.Append(_expression[_index + 1]);
                    _index += 2;
                    continue;
                }

                if (current == '{')
                {
                    Flush(literal);
                    AppendParameter();
                    continue;
                }

                if (current == '(')
                {
                    Flush(literal);
                    _index++;
                    _pattern.Append("(?:");
                    ParseUntil(stopAtParen: true);
                    _pattern.Append(")?");
                    continue;
                }

                if (current == ')' && stopAtParen)
                {
                    Flush(literal);
                    _index++;
                    return;
                }

                literal.Append(current);
                _index++;
            }

            Flush(literal);
        }

        private void AppendParameter()
        {
            var end = _expression.IndexOf('}', _index);
            if (end < 0)
            {
                AppendLiteral(_expression.Substring(_index));
                _index = _expression.Length;
                return;
            }

            var name = _expression.Substring(_index + 1, end - _index - 1).Trim();
            _index = end + 1;
            switch (name)
            {
                case "string":
                    _stringGroups.Add(_nextGroup);
                    _nextGroup++;
                    _pattern.Append(QuotedString);
                    break;
                case "int":
                case "long":
                case "short":
                case "byte":
                    _pattern.Append(@"-?\d+");
                    break;
                case "float":
                case "double":
                case "bigdecimal":
                case "decimal":
                    _pattern.Append(@"-?\d+(?:\.\d+)?");
                    break;
                case "word":
                    _pattern.Append(@"\S+");
                    break;
                default:
                    _pattern.Append(".*?");
                    break;
            }
        }

        private void Flush(StringBuilder literal)
        {
            if (literal.Length == 0)
            {
                return;
            }

            var text = literal.ToString();
            literal.Clear();
            AppendLiteral(text);
        }

        private void AppendLiteral(string text)
        {
            var index = 0;
            while (index < text.Length)
            {
                if (char.IsWhiteSpace(text[index]))
                {
                    var start = index;
                    while (index < text.Length && char.IsWhiteSpace(text[index]))
                    {
                        index++;
                    }

                    var spaces = text.Substring(start, index - start);
                    _pattern.Append(Regex.Escape(spaces));
                    Specificity += spaces.Length;
                    continue;
                }

                var wordStart = index;
                while (index < text.Length && !char.IsWhiteSpace(text[index]))
                {
                    index++;
                }

                var word = text.Substring(wordStart, index - wordStart);
                var parts = word.Split('/');
                var alternative = parts.Length > 1 && parts.All(part => part.Length > 0 && part.All(char.IsLetterOrDigit));
                if (!alternative)
                {
                    _pattern.Append(Regex.Escape(word));
                    Specificity += word.Length;
                    continue;
                }

                _pattern.Append("(?:");
                for (var part = 0; part < parts.Length; part++)
                {
                    if (part > 0)
                    {
                        _pattern.Append('|');
                    }

                    _pattern.Append(Regex.Escape(parts[part]));
                }

                _pattern.Append(')');
                Specificity += parts.Min(part => part.Length);
            }
        }
    }
}
