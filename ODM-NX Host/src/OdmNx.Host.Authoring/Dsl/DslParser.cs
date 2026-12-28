using System.Globalization;
using OdmNx.Host.Authoring.Contracts;
using OdmNx.ParamEngine.Core.Evaluation;
using OdmNx.ParamEngine.Core.Expressions;

namespace OdmNx.Host.Authoring.Dsl;

internal sealed class DslParser
{
    private readonly IReadOnlyList<DslToken> _tokens;
    private readonly HashSet<string> _templateNames;
    private readonly Dictionary<string, ConditionNode> _templates = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<HashSet<string>> _variableScopes = new();
    private int _index;

    private DslParser(IReadOnlyList<DslToken> tokens, HashSet<string> templateNames)
    {
        _tokens = tokens;
        _templateNames = templateNames;
    }

    public static RuleSetSnapshot Parse(IReadOnlyList<DslToken> tokens)
    {
        var templateNames = ScanTemplateNames(tokens);
        var parser = new DslParser(tokens, templateNames);
        return parser.ParseDocument();
    }

    public static ConditionNode ParseCondition(IReadOnlyList<DslToken> tokens)
    {
        var templateNames = ScanTemplateNames(tokens);
        var parser = new DslParser(tokens, templateNames);
        var condition = parser.ParseCondition();
        parser.MatchSymbol(";");
        if (!parser.IsAtEnd)
            throw parser.Syntax($"Unexpected token '{parser.Current.Text}' after condition.", parser.Current);
        return condition;
    }

    private static HashSet<string> ScanTemplateNames(IReadOnlyList<DslToken> tokens)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var parenDepth = 0;
        var bracketDepth = 0;
        var braceDepth = 0;
        for (var i = 0; i < tokens.Count - 1; i++)
        {
            var token = tokens[i];
            if (token.Kind == DslTokenKind.Symbol)
            {
                switch (token.Text)
                {
                    case "(": parenDepth++; break;
                    case ")": parenDepth = Math.Max(0, parenDepth - 1); break;
                    case "[": bracketDepth++; break;
                    case "]": bracketDepth = Math.Max(0, bracketDepth - 1); break;
                    case "{": braceDepth++; break;
                    case "}": braceDepth = Math.Max(0, braceDepth - 1); break;
                }
            }

            if (parenDepth == 0 && bracketDepth == 0 && braceDepth == 0 &&
                IsKeyword(token, "template") &&
                tokens[i + 1].Kind == DslTokenKind.Identifier)
            {
                names.Add(tokens[i + 1].Text);
            }
        }

        return names;
    }

    private RuleSetSnapshot ParseDocument()
    {
        string? version = null;
        var schemaVersion = RuleSetSnapshot.CurrentSchemaVersion;
        var rules = new List<RuleDefinition>();

        while (!IsAtEnd)
        {
            if (MatchSymbol(";"))
                continue;

            if (CheckKeyword("template"))
            {
                ParseTemplateDefinition();
                continue;
            }

            if (CheckKeyword("ruleset"))
            {
                ParseRulesetHeader(ref version, ref schemaVersion);
                continue;
            }

            if (CheckKeyword("rule"))
            {
                if (version is null)
                    throw Syntax("The 'ruleset' header must appear before rules.", Current);
                rules.Add(ParseRule());
                continue;
            }

            throw Syntax($"Unexpected token '{Current.Text}'.", Current);
        }

        if (version is null)
            throw Syntax("The 'ruleset' header is required.", Current);

        if (_templates.Count > 0 && rules.Count > 0)
        {
            for (var i = 0; i < rules.Count; i++)
            {
                var expanded = TemplateExpander.Expand(
                    rules[i].Condition,
                    _templates,
                    new HashSet<string>(StringComparer.OrdinalIgnoreCase));
                rules[i] = rules[i] with { Condition = expanded };
            }
        }

        return new RuleSetSnapshot
        {
            Version = version,
            SchemaVersion = schemaVersion,
            Rules = rules
        };
    }

    private void ParseTemplateDefinition()
    {
        ExpectKeyword("template");
        var nameToken = ExpectIdentifierToken();
        ExpectSymbol("=");
        var body = ParseCondition();
        if (!_templates.TryAdd(nameToken.Text, body))
            throw Syntax($"Template '{nameToken.Text}' is defined more than once.", nameToken);
        MatchSymbol(";");
    }

    private void ParseRulesetHeader(ref string? version, ref string schemaVersion)
    {
        ExpectKeyword("ruleset");
        while (CheckKeyword("version") || CheckKeyword("schemaVersion"))
        {
            if (MatchKeyword("version"))
            {
                version = ExpectString();
            }
            else
            {
                ExpectKeyword("schemaVersion");
                schemaVersion = ExpectString();
            }
        }

        if (version is null)
            throw Syntax("The 'ruleset' header requires a version.", Current);
    }

    private RuleDefinition ParseRule()
    {
        ExpectKeyword("rule");
        var ruleId = ExpectIdentifier();
        ExpectKeyword("priority");
        var priority = ExpectInt();
        var isActive = true;
        var stopOnMatch = false;

        while (true)
        {
            if (MatchKeyword("isActive"))
            {
                isActive = ExpectBool();
                continue;
            }

            if (MatchKeyword("stopOnMatch"))
            {
                stopOnMatch = ExpectBool();
                continue;
            }

            break;
        }

        ExpectKeyword("when");
        var condition = ParseCondition();
        ExpectKeyword("then");
        ExpectSymbol("{");

        var actions = new List<AssignAction>();
        while (!CheckSymbol("}"))
        {
            if (IsAtEnd)
                throw Syntax("Expected '}' to close rule actions.", Current);
            if (MatchSymbol(";"))
                continue;
            actions.Add(ParseAction());
            MatchSymbol(";");
        }

        ExpectSymbol("}");
        MatchSymbol(";");

        if (actions.Count == 0)
            throw Syntax($"Rule '{ruleId}' must contain at least one action.", Current);

        return new RuleDefinition
        {
            RuleId = ruleId,
            Priority = priority,
            IsActive = isActive,
            StopOnMatch = stopOnMatch,
            Condition = condition,
            Actions = actions
        };
    }

    private AssignAction ParseAction()
    {
        var target = ExpectIdentifier();
        ExpectSymbol("=");
        var value = ParseValue();
        var isRequired = false;
        object? defaultValue = null;

        while (true)
        {
            if (MatchKeyword("isRequired"))
            {
                isRequired = ExpectBool();
                continue;
            }

            if (MatchKeyword("required"))
            {
                isRequired = true;
                continue;
            }

            if (MatchKeyword("defaultValue") || MatchKeyword("default"))
            {
                var defaultExpression = ParseValue();
                if (defaultExpression is not LiteralExpression literal)
                {
                    throw Syntax("Action default value must be a literal.", Current);
                }

                defaultValue = literal.Value;
                continue;
            }

            break;
        }

        return new AssignAction
        {
            TargetParameter = target,
            Value = value,
            IsRequired = isRequired,
            DefaultValue = defaultValue
        };
    }

    private ConditionNode ParseCondition() => ParseOrCondition();

    private ConditionNode ParseOrCondition()
    {
        var first = ParseAndCondition();
        if (!CheckKeyword("or"))
            return first;

        var children = new List<ConditionNode> { first };
        while (MatchKeyword("or"))
            children.Add(ParseAndCondition());
        return new OrNode(children);
    }

    private ConditionNode ParseAndCondition()
    {
        var first = ParseNotCondition();
        if (!CheckKeyword("and"))
            return first;

        var children = new List<ConditionNode> { first };
        while (MatchKeyword("and"))
            children.Add(ParseNotCondition());
        return new AndNode(children);
    }

    private ConditionNode ParseNotCondition()
    {
        if (MatchKeyword("not"))
            return new NotNode(ParseNotCondition());
        return ParsePrimaryCondition();
    }

    private ConditionNode ParsePrimaryCondition()
    {
        if (MatchSymbol("("))
        {
            var condition = ParseOrCondition();
            ExpectSymbol(")");
            return condition;
        }

        if (CheckKeyword("exists"))
            return new ExistsNode(ParseSingleConditionValue("exists"));
        if (CheckKeyword("isMissing"))
            return new IsMissingNode(ParseSingleConditionValue("isMissing"));
        if (CheckKeyword("isNull"))
            return new IsNullNode(ParseSingleConditionValue("isNull"));
        if (CheckKeyword("isEmpty"))
            return new IsEmptyNode(ParseSingleConditionValue("isEmpty"));
        if (CheckKeyword("any"))
            return ParseQuantifier(isAny: true);
        if (CheckKeyword("all"))
            return ParseQuantifier(isAny: false);
        if (CheckKeyword("between"))
            return ParseBetween();
        if (CheckKeyword("let"))
            return ParseLetCondition();

        if (IsStandaloneTemplateReference())
        {
            var token = Current;
            Advance();
            if (_templateNames.Contains(token.Text))
                return new TemplateReferenceNode(token.Text, token.Line, token.Column);

            throw new AuthoringDslException(
                RuleAuthoringDiagnosticCodes.MacroNotFound,
                $"Template '{token.Text}' was not found.",
                token.Line,
                token.Column);
        }

        var left = ParseValue();
        if (MatchKeyword("in"))
        {
            var right = ParseValue();
            if (right is not ListExpression list)
                throw Syntax("Expected a list literal after 'in'.", Current);
            return new InNode(left, list.Items);
        }

        var comparisonOperator = ParseComparisonOperator();
        var rightValue = ParseValue();
        decimal? tolerance = null;
        var caseSensitive = false;
        while (true)
        {
            if (MatchKeyword("tolerance"))
            {
                var token = ExpectNumberToken();
                tolerance = Convert.ToDecimal(token.Value, CultureInfo.InvariantCulture);
                continue;
            }

            if (MatchKeyword("caseSensitive"))
            {
                caseSensitive = ExpectBool();
                continue;
            }

            break;
        }

        return new ComparisonNode(left, comparisonOperator, rightValue)
        {
            Tolerance = tolerance,
            CaseSensitive = caseSensitive
        };
    }

    private ValueExpression ParseSingleConditionValue(string keyword)
    {
        ExpectKeyword(keyword);
        ExpectSymbol("(");
        var value = ParseValue();
        ExpectSymbol(")");
        return value;
    }

    private ConditionNode ParseQuantifier(bool isAny)
    {
        ExpectKeyword(isAny ? "any" : "all");
        ExpectSymbol("(");
        var collection = ParseValue();
        ExpectSymbol(",");
        var variable = ExpectIdentifier();
        if (!MatchSymbol(":") && !MatchSymbol("=>"))
            throw Syntax("Expected ':' or '=>' after quantifier variable.", Current);
        PushVariable(variable);
        try
        {
            var predicate = ParseCondition();
            ExpectSymbol(")");
            return isAny
                ? new AnyNode(collection, variable, predicate)
                : new AllNode(collection, variable, predicate);
        }
        finally
        {
            PopVariable();
        }
    }

    private ConditionNode ParseBetween()
    {
        ExpectKeyword("between");
        ExpectSymbol("(");
        var value = ParseValue();
        ExpectSymbol(",");
        var lower = ParseValue();
        ExpectSymbol(",");
        var upper = ParseValue();
        var includeLower = true;
        var includeUpper = true;
        if (MatchSymbol(","))
        {
            includeLower = ExpectBool();
            if (MatchSymbol(","))
                includeUpper = ExpectBool();
        }

        ExpectSymbol(")");
        return new BetweenNode(value, lower, upper, includeLower, includeUpper);
    }

    private ConditionNode ParseLetCondition()
    {
        ExpectKeyword("let");
        var name = ExpectIdentifier();
        ExpectSymbol("=");
        var value = ParseValue();
        ExpectKeyword("in");
        PushVariable(name);
        try
        {
            var body = ParseCondition();
            return new LetNode(name, value, body);
        }
        finally
        {
            PopVariable();
        }
    }

    private ValueExpression ParseValue() => ParseAdditive();

    private ValueExpression ParseAdditive()
    {
        var left = ParseMultiplicative();
        while (true)
        {
            if (MatchSymbol("+"))
            {
                left = new ArithmeticExpression(ArithmeticOperator.Add, left, ParseMultiplicative());
                continue;
            }

            if (MatchSymbol("-"))
            {
                left = new ArithmeticExpression(ArithmeticOperator.Subtract, left, ParseMultiplicative());
                continue;
            }

            return left;
        }
    }

    private ValueExpression ParseMultiplicative()
    {
        var left = ParseUnary();
        while (true)
        {
            if (MatchSymbol("*"))
            {
                left = new ArithmeticExpression(ArithmeticOperator.Multiply, left, ParseUnary());
                continue;
            }

            if (MatchSymbol("/"))
            {
                left = new ArithmeticExpression(ArithmeticOperator.Divide, left, ParseUnary());
                continue;
            }

            if (MatchSymbol("%"))
            {
                left = new ArithmeticExpression(ArithmeticOperator.Modulo, left, ParseUnary());
                continue;
            }

            return left;
        }
    }

    private ValueExpression ParseUnary()
    {
        if (MatchSymbol("-"))
            return new UnaryExpression(UnaryOperator.Negate, ParseUnary());
        if (MatchSymbol("+"))
            return ParseUnary();
        return ParsePrimaryValue();
    }

    private ValueExpression ParsePrimaryValue()
    {
        if (Current.Kind == DslTokenKind.Number)
        {
            var token = Current;
            Advance();
            return new LiteralExpression(token.Value);
        }

        if (Current.Kind == DslTokenKind.String)
        {
            var token = Current;
            Advance();
            return new LiteralExpression(token.Value);
        }

        if (MatchKeyword("true"))
            return new LiteralExpression(true);
        if (MatchKeyword("false"))
            return new LiteralExpression(false);
        if (MatchKeyword("null"))
            return new LiteralExpression(null);

        if (MatchSymbol("("))
        {
            var value = ParseValue();
            ExpectSymbol(")");
            return value;
        }

        if (MatchSymbol("["))
        {
            var items = new List<ValueExpression>();
            if (!CheckSymbol("]"))
            {
                do
                {
                    items.Add(ParseValue());
                }
                while (MatchSymbol(","));
            }

            ExpectSymbol("]");
            return new ListExpression(items);
        }

        if (CheckKeyword("if"))
        {
            ExpectKeyword("if");
            var condition = ParseCondition();
            ExpectKeyword("then");
            var thenValue = ParseValue();
            ExpectKeyword("else");
            var elseValue = ParseValue();
            return new IfExpression(condition, thenValue, elseValue);
        }

        if (CheckKeyword("let"))
        {
            ExpectKeyword("let");
            var name = ExpectIdentifier();
            ExpectSymbol("=");
            var value = ParseValue();
            ExpectKeyword("in");
            PushVariable(name);
            try
            {
                var body = ParseValue();
                return new LetExpression(name, value, body);
            }
            finally
            {
                PopVariable();
            }
        }

        if (CheckKeyword("switch"))
            return ParseSwitchValue();

        if (Current.Kind == DslTokenKind.Identifier)
        {
            if (IsKeyword(Current, "map") && PeekSymbol(1, "("))
                return ParseMapValue();
            if (IsKeyword(Current, "filter") && PeekSymbol(1, "("))
                return ParseFilterValue();
            if (IsKeyword(Current, "count") && PeekSymbol(1, "("))
                return ParseCountValue();
            if (IsKeyword(Current, "index") && PeekSymbol(1, "("))
                return ParseIndexValue();

            if (PeekSymbol(1, "("))
            {
                var name = Advance().Text;
                ExpectSymbol("(");
                var arguments = new List<ValueExpression>();
                if (!CheckSymbol(")"))
                {
                    do
                    {
                        arguments.Add(ParseValue());
                    }
                    while (MatchSymbol(","));
                }

                ExpectSymbol(")");
                return new FunctionExpression(name, arguments);
            }

            var identifier = Advance();
            if (identifier.Text.Contains('.'))
                return new FieldExpression(identifier.Text);
            if (IsVariableInScope(identifier.Text))
                return new VariableExpression(identifier.Text);
            return new FieldExpression(identifier.Text);
        }

        throw Syntax($"Expected a value expression, but found '{Current.Text}'.", Current);
    }

    private ValueExpression ParseSwitchValue()
    {
        ExpectKeyword("switch");
        var discriminant = ParseValue();
        ExpectSymbol("{");
        var cases = new List<SwitchCase>();
        ValueExpression? defaultExpression = null;

        while (!CheckSymbol("}"))
        {
            if (IsAtEnd)
                throw Syntax("Expected '}' to close switch expression.", Current);
            if (MatchSymbol(",") || MatchSymbol(";"))
                continue;

            if (MatchKeyword("else"))
            {
                ExpectSymbol("=>");
                defaultExpression = ParseValue();
                continue;
            }

            var when = ParseValue();
            ExpectSymbol("=>");
            var then = ParseValue();
            cases.Add(new SwitchCase(when, then));
        }

        ExpectSymbol("}");
        return new SwitchExpression(discriminant, cases, defaultExpression);
    }

    private ValueExpression ParseMapValue()
    {
        Advance(); // map
        ExpectSymbol("(");
        var collection = ParseValue();
        ExpectSymbol(",");
        var variable = ExpectIdentifier();
        if (!MatchSymbol("=>") && !MatchSymbol(":"))
            throw Syntax("Expected '=>' after map variable.", Current);
        PushVariable(variable);
        try
        {
            var body = ParseValue();
            ExpectSymbol(")");
            return new MapExpression(collection, variable, body);
        }
        finally
        {
            PopVariable();
        }
    }

    private ValueExpression ParseFilterValue()
    {
        Advance(); // filter
        ExpectSymbol("(");
        var collection = ParseValue();
        ExpectSymbol(",");
        var variable = ExpectIdentifier();
        if (!MatchSymbol("=>") && !MatchSymbol(":"))
            throw Syntax("Expected '=>' after filter variable.", Current);
        PushVariable(variable);
        try
        {
            var predicate = ParseCondition();
            ExpectSymbol(")");
            return new FilterExpression(collection, variable, predicate);
        }
        finally
        {
            PopVariable();
        }
    }

    private ValueExpression ParseCountValue()
    {
        Advance(); // count
        ExpectSymbol("(");
        var collection = ParseValue();
        if (!MatchSymbol(","))
        {
            ExpectSymbol(")");
            return new CountExpression(collection);
        }

        var variable = ExpectIdentifier();
        if (!MatchSymbol("=>") && !MatchSymbol(":"))
            throw Syntax("Expected '=>' after count variable.", Current);
        PushVariable(variable);
        try
        {
            var predicate = ParseCondition();
            ExpectSymbol(")");
            return new CountExpression(collection, variable, predicate);
        }
        finally
        {
            PopVariable();
        }
    }

    private ValueExpression ParseIndexValue()
    {
        Advance(); // index
        ExpectSymbol("(");
        var collection = ParseValue();
        ExpectSymbol(",");
        var index = ParseValue();
        ExpectSymbol(")");
        return new IndexExpression(collection, index);
    }

    private ComparisonOperator ParseComparisonOperator()
    {
        if (Current.Kind == DslTokenKind.Symbol)
        {
            var symbol = Current.Text;
            ComparisonOperator? mapped = symbol switch
            {
                "==" or "=" => ComparisonOperator.Equal,
                "!=" => ComparisonOperator.NotEqual,
                ">" => ComparisonOperator.GreaterThan,
                ">=" => ComparisonOperator.GreaterThanOrEqual,
                "<" => ComparisonOperator.LessThan,
                "<=" => ComparisonOperator.LessThanOrEqual,
                _ => null
            };
            if (mapped is not null)
            {
                Advance();
                return mapped.Value;
            }
        }

        if (Current.Kind == DslTokenKind.Identifier)
        {
            var operatorName = Current.Text.ToLowerInvariant();
            ComparisonOperator? mapped = operatorName switch
            {
                "contains" => ComparisonOperator.Contains,
                "startswith" => ComparisonOperator.StartsWith,
                "endswith" => ComparisonOperator.EndsWith,
                "regex" => ComparisonOperator.Regex,
                _ => null
            };
            if (mapped is not null)
            {
                Advance();
                return mapped.Value;
            }
        }

        throw Syntax($"Expected a comparison operator, but found '{Current.Text}'.", Current);
    }

    private bool IsStandaloneTemplateReference()
    {
        if (Current.Kind != DslTokenKind.Identifier)
            return false;
        if (Current.Text.Contains('.'))
            return false;
        if (IsKeyword(Current, "true") || IsKeyword(Current, "false") || IsKeyword(Current, "null"))
            return false;
        if (IsKeyword(Current, "in") || IsKeyword(Current, "and") || IsKeyword(Current, "or") ||
            IsKeyword(Current, "then") || IsKeyword(Current, "else") || IsKeyword(Current, "when"))
        {
            return false;
        }

        var next = Peek(1);
        if (next.Kind == DslTokenKind.Symbol &&
            next.Text is "(" or "+" or "-" or "*" or "/" or "%" or "[")
        {
            return false;
        }

        if (IsComparisonOperatorToken(next) || IsKeyword(next, "in"))
            return false;
        return true;
    }

    private static bool IsComparisonOperatorToken(DslToken token)
    {
        if (token.Kind == DslTokenKind.Symbol &&
            token.Text is "==" or "=" or "!=" or ">" or ">=" or "<" or "<=")
        {
            return true;
        }

        return token.Kind == DslTokenKind.Identifier &&
               token.Text.ToLowerInvariant() is "contains" or "startswith" or "endswith" or "regex";
    }

    private void PushVariable(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw Syntax("Variable name must not be empty.", Current);
        _variableScopes.Add(new HashSet<string>(StringComparer.OrdinalIgnoreCase) { name });
    }

    private void PopVariable()
    {
        if (_variableScopes.Count > 0)
            _variableScopes.RemoveAt(_variableScopes.Count - 1);
    }

    private bool IsVariableInScope(string name)
        => _variableScopes.Any(scope => scope.Contains(name));

    private DslToken Current => Peek(0);

    private DslToken Peek(int offset)
    {
        var index = _index + offset;
        if (index < 0)
            return _tokens[0];
        return index >= _tokens.Count ? _tokens[^1] : _tokens[index];
    }

    private bool IsAtEnd => Current.Kind == DslTokenKind.EndOfFile;

    private bool CheckKeyword(string keyword) => IsKeyword(Current, keyword);

    private bool MatchKeyword(string keyword)
    {
        if (!CheckKeyword(keyword))
            return false;
        Advance();
        return true;
    }

    private void ExpectKeyword(string keyword)
    {
        if (!MatchKeyword(keyword))
            throw Syntax($"Expected keyword '{keyword}', but found '{Current.Text}'.", Current);
    }

    private static bool IsKeyword(DslToken token, string keyword)
        => token.Kind == DslTokenKind.Identifier &&
           !token.Text.Contains('.') &&
           string.Equals(token.Text, keyword, StringComparison.OrdinalIgnoreCase);

    private bool CheckSymbol(string symbol)
        => Current.Kind == DslTokenKind.Symbol && Current.Text == symbol;

    private bool MatchSymbol(string symbol)
    {
        if (!CheckSymbol(symbol))
            return false;
        Advance();
        return true;
    }

    private void ExpectSymbol(string symbol)
    {
        if (!MatchSymbol(symbol))
            throw Syntax($"Expected symbol '{symbol}', but found '{Current.Text}'.", Current);
    }

    private bool PeekSymbol(int offset, string symbol)
    {
        var token = Peek(offset);
        return token.Kind == DslTokenKind.Symbol && token.Text == symbol;
    }

    private DslToken ExpectIdentifierToken()
    {
        if (Current.Kind != DslTokenKind.Identifier)
            throw Syntax($"Expected identifier, but found '{Current.Text}'.", Current);
        return Advance();
    }

    private string ExpectIdentifier() => ExpectIdentifierToken().Text;

    private string ExpectString()
    {
        if (Current.Kind != DslTokenKind.String)
            throw Syntax($"Expected string literal, but found '{Current.Text}'.", Current);
        return Advance().Value?.ToString() ?? string.Empty;
    }

    private int ExpectInt()
    {
        var token = ExpectNumberToken();
        var value = Convert.ToDecimal(token.Value, CultureInfo.InvariantCulture);
        if (value != decimal.Truncate(value) || value < int.MinValue || value > int.MaxValue)
            throw Syntax($"Expected integer, but found '{token.Text}'.", token);
        return (int)value;
    }

    private DslToken ExpectNumberToken()
    {
        if (Current.Kind != DslTokenKind.Number)
            throw Syntax($"Expected number, but found '{Current.Text}'.", Current);
        return Advance();
    }

    private bool ExpectBool()
    {
        if (MatchKeyword("true"))
            return true;
        if (MatchKeyword("false"))
            return false;
        throw Syntax($"Expected boolean 'true' or 'false', but found '{Current.Text}'.", Current);
    }

    private DslToken Advance()
    {
        var token = Current;
        if (_index < _tokens.Count - 1)
            _index++;
        return token;
    }

    private AuthoringDslException Syntax(string message, DslToken token)
        => new(RuleAuthoringDiagnosticCodes.DslSyntax, message, token.Line, token.Column);
}
