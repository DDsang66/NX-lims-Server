using OdmNx.ParamEngine.Core.Evaluation;
using OdmNx.ParamEngine.Core.Expressions;

namespace OdmNx.ParamEngine.Core.Validation;

/// <summary>
/// 规则集静态校验配置。默认限制用于防止异常规则导致过深递归或超大表达式树。
/// </summary>
public sealed class RuleSetValidationOptions
{
    /// <summary>单个条件/值表达式的最大嵌套深度（节点层级数）。</summary>
    public int MaxDepth { get; init; } = 32;

    /// <summary>单条规则内条件与动作表达式合计允许的最大 AST 节点数。</summary>
    public int MaxNodesPerRule { get; init; } = 2000;

    /// <summary>单条规则允许的最大动作数量。</summary>
    public int MaxActionsPerRule { get; init; } = 100;
}

/// <summary>
/// 单条规则集校验问题，包含稳定错误码、可读说明、所属规则 Id 与 AST 路径。
/// </summary>
public sealed record RuleSetValidationIssue(
    string Code,
    string Message,
    string? RuleId = null,
    string? Path = null);

/// <summary>
/// 规则集静态校验结果；<see cref="IsValid"/> 为 true 时 <see cref="Issues"/> 为空。
/// </summary>
public sealed class RuleSetValidationResult
{
    /// <summary>使用校验问题列表构造结果。</summary>
    public RuleSetValidationResult(IReadOnlyList<RuleSetValidationIssue> issues)
    {
        Issues = issues ?? throw new ArgumentNullException(nameof(issues));
    }

    /// <summary>是否存在校验问题。</summary>
    public bool IsValid => Issues.Count == 0;

    /// <summary>全部校验问题，按发现顺序排列。</summary>
    public IReadOnlyList<RuleSetValidationIssue> Issues { get; }
}

/// <summary>
/// 规则集校验失败时抛出的异常，由运行时在加载快照后立即抛出，避免带病执行规则。
/// </summary>
public sealed class RuleSetValidationException : Exception
{
    /// <summary>使用校验结果构造异常，并把问题摘要拼入异常消息。</summary>
    public RuleSetValidationException(RuleSetValidationResult result)
        : base(BuildMessage(result))
    {
        Result = result ?? throw new ArgumentNullException(nameof(result));
    }

    /// <summary>完整的校验结果与问题列表。</summary>
    public RuleSetValidationResult Result { get; }

    /// <summary>把前若干条问题拼接为一行可读消息。</summary>
    private static string BuildMessage(RuleSetValidationResult result)
    {
        var preview = result.Issues
            .Take(5)
            .Select(issue => string.IsNullOrEmpty(issue.RuleId)
                ? $"[{issue.Code}] {issue.Message}"
                : $"[{issue.Code}] ({issue.RuleId}) {issue.Message}");
        return "Rule set validation failed: " + string.Join("; ", preview);
    }
}

/// <summary>
/// 规则集静态校验器：在求值前检查结构、标识、函数白名单、变量作用域、容差配置与深度/节点限制。
/// 校验器不访问宿主数据，也不执行任何表达式，只做确定性的结构检查。
/// </summary>
public sealed class RuleSetValidator
{
    private static readonly HashSet<string> EmptyScope = new(StringComparer.OrdinalIgnoreCase);

    private readonly RuleSetValidationOptions _options;

    /// <summary>
    /// 创建校验器；未提供选项时使用默认深度/节点/动作上限。
    /// </summary>
    public RuleSetValidator(RuleSetValidationOptions? options = null)
    {
        _options = options ?? new RuleSetValidationOptions();
        if (_options.MaxDepth <= 0 || _options.MaxNodesPerRule <= 0 || _options.MaxActionsPerRule <= 0)
            throw new ArgumentOutOfRangeException(nameof(options), "Validation limits must be positive.");
    }

    /// <summary>使用默认校验选项的单例实例，供运行时直接复用。</summary>
    public static RuleSetValidator Default { get; } = new();

    /// <summary>
    /// 校验规则集快照并返回全部问题；不会因单个问题提前抛异常。
    /// </summary>
    public RuleSetValidationResult Validate(RuleSetSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        var state = new ValidationState(_options);

        if (string.IsNullOrWhiteSpace(snapshot.Version))
            state.Add("version.empty", "Rule set version must not be empty.");

        if (!string.Equals(snapshot.SchemaVersion, RuleSetSnapshot.CurrentSchemaVersion, StringComparison.Ordinal))
        {
            state.Add(
                "schemaVersion.unsupported",
                $"Unsupported schema version '{snapshot.SchemaVersion}'. Expected '{RuleSetSnapshot.CurrentSchemaVersion}'.");
        }

        if (snapshot.Rules is null)
        {
            state.Add("rules.null", "Rule set rules must not be null.");
            return state.ToResult();
        }

        var seenRuleIds = new HashSet<string>(StringComparer.Ordinal);
        for (var ruleIndex = 0; ruleIndex < snapshot.Rules.Count; ruleIndex++)
        {
            var rule = snapshot.Rules[ruleIndex];
            var rulePath = $"rules[{ruleIndex}]";

            if (rule is null)
            {
                state.Add("rule.null", "Rule entry must not be null.", null, rulePath);
                continue;
            }

            state.ResetRuleNodeBudget();

            var ruleId = string.IsNullOrWhiteSpace(rule.RuleId) ? null : rule.RuleId.Trim();
            if (ruleId is null)
                state.Add("rule.id.empty", "Rule id must not be empty.", null, rulePath);
            else if (!seenRuleIds.Add(ruleId))
                state.Add("rule.id.duplicate", $"Duplicate rule id '{ruleId}'.", ruleId, $"{rulePath}.ruleId");

            if (rule.Priority < 0)
            {
                state.Add(
                    "rule.priority.negative",
                    $"Rule priority must be >= 0 but was {rule.Priority}.",
                    ruleId,
                    $"{rulePath}.priority");
            }

            if (rule.Condition is null)
            {
                state.Add("rule.condition.null", "Rule condition must not be null.", ruleId, $"{rulePath}.condition");
            }
            else
            {
                ValidateCondition(state, rule.Condition, EmptyScope, ruleId, $"{rulePath}.condition", 1);
            }

            if (rule.Actions is null)
            {
                state.Add("rule.actions.null", "Rule actions must not be null.", ruleId, $"{rulePath}.actions");
                continue;
            }

            if (rule.Actions.Count > _options.MaxActionsPerRule)
            {
                state.Add(
                    "limit.actions",
                    $"Rule has {rule.Actions.Count} actions, exceeding limit {_options.MaxActionsPerRule}.",
                    ruleId,
                    $"{rulePath}.actions");
            }

            for (var actionIndex = 0; actionIndex < rule.Actions.Count; actionIndex++)
            {
                var action = rule.Actions[actionIndex];
                var actionPath = $"{rulePath}.actions[{actionIndex}]";
                if (action is null)
                {
                    state.Add("action.null", "Action entry must not be null.", ruleId, actionPath);
                    continue;
                }

                if (string.IsNullOrWhiteSpace(action.TargetParameter))
                {
                    state.Add(
                        "action.target.empty",
                        "Action target parameter must not be empty.",
                        ruleId,
                        $"{actionPath}.targetParameter");
                }

                if (action.Value is null)
                {
                    state.Add("action.value.null", "Action value expression must not be null.", ruleId, $"{actionPath}.value");
                    continue;
                }

                ValidateValue(state, action.Value, EmptyScope, ruleId, $"{actionPath}.value", 1);
            }
        }

        return state.ToResult();
    }

    /// <summary>
    /// 递归校验条件节点：检查节点预算/深度、子节点空值、容差配置，并在量词/let 处扩展变量作用域。
    /// </summary>
    private static void ValidateCondition(
        ValidationState state,
        ConditionNode node,
        IReadOnlySet<string> scope,
        string? ruleId,
        string path,
        int depth)
    {
        if (!state.EnterNode(ruleId, path, depth))
            return;

        switch (node)
        {
            case AndNode and:
                ValidateChildren(state, and.Children, scope, ruleId, path, depth);
                break;

            case OrNode or:
                ValidateChildren(state, or.Children, scope, ruleId, path, depth);
                break;

            case NotNode not:
                if (not.Child is null)
                    state.Add("not.child.null", "Not node requires a child condition.", ruleId, $"{path}.child");
                else
                    ValidateCondition(state, not.Child, scope, ruleId, $"{path}.child", depth + 1);
                break;

            case ComparisonNode comparison:
                ValidateComparison(state, comparison, scope, ruleId, path, depth);
                break;

            case InNode @in:
                if (@in.Value is null)
                    state.Add("in.value.null", "In node requires a value expression.", ruleId, $"{path}.value");
                else
                    ValidateValue(state, @in.Value, scope, ruleId, $"{path}.value", depth + 1);

                if (@in.Values is null)
                {
                    state.Add("in.values.null", "In node requires a values array.", ruleId, $"{path}.values");
                }
                else
                {
                    for (var i = 0; i < @in.Values.Count; i++)
                    {
                        if (@in.Values[i] is null)
                            state.Add("in.entry.null", "In node candidate must not be null.", ruleId, $"{path}.values[{i}]");
                        else
                            ValidateValue(state, @in.Values[i], scope, ruleId, $"{path}.values[{i}]", depth + 1);
                    }
                }
                break;

            case ExistsNode exists:
                ValidateUnaryValue(state, exists.Value, scope, ruleId, path, depth, "exists.value.null");
                break;

            case IsMissingNode isMissing:
                ValidateUnaryValue(state, isMissing.Value, scope, ruleId, path, depth, "isMissing.value.null");
                break;

            case IsNullNode isNull:
                ValidateUnaryValue(state, isNull.Value, scope, ruleId, path, depth, "isNull.value.null");
                break;

            case IsEmptyNode isEmpty:
                ValidateUnaryValue(state, isEmpty.Value, scope, ruleId, path, depth, "isEmpty.value.null");
                break;

            case AnyNode any:
                ValidateQuantifier(state, any.Collection, any.ItemVariable, any.Predicate, scope, ruleId, path, depth);
                break;

            case AllNode all:
                ValidateQuantifier(state, all.Collection, all.ItemVariable, all.Predicate, scope, ruleId, path, depth);
                break;

            case BetweenNode between:
                if (between.Value is null)
                    state.Add("between.value.null", "Between node requires a value expression.", ruleId, $"{path}.value");
                else
                    ValidateValue(state, between.Value, scope, ruleId, $"{path}.value", depth + 1);

                if (between.Lower is null)
                    state.Add("between.lower.null", "Between node requires a lower bound.", ruleId, $"{path}.lower");
                else
                    ValidateValue(state, between.Lower, scope, ruleId, $"{path}.lower", depth + 1);

                if (between.Upper is null)
                    state.Add("between.upper.null", "Between node requires an upper bound.", ruleId, $"{path}.upper");
                else
                    ValidateValue(state, between.Upper, scope, ruleId, $"{path}.upper", depth + 1);
                break;

            case LetNode let:
                ValidateLetCondition(state, let, scope, ruleId, path, depth);
                break;

            default:
                state.Add(
                    "condition.unsupported",
                    $"Unsupported condition node type '{node.GetType().Name}'.",
                    ruleId,
                    path);
                break;
        }
    }

    /// <summary>
    /// 校验 And/Or 的子条件列表：要求非空且逐项递归检查。
    /// </summary>
    private static void ValidateChildren(
        ValidationState state,
        IReadOnlyList<ConditionNode>? children,
        IReadOnlySet<string> scope,
        string? ruleId,
        string path,
        int depth)
    {
        if (children is null)
        {
            state.Add("condition.children.null", "Logical node requires a children array.", ruleId, $"{path}.children");
            return;
        }

        if (children.Count == 0)
        {
            state.Add("condition.children.empty", "Logical node requires at least one child.", ruleId, $"{path}.children");
            return;
        }

        for (var i = 0; i < children.Count; i++)
        {
            if (children[i] is null)
                state.Add("condition.child.null", "Condition child must not be null.", ruleId, $"{path}.children[{i}]");
            else
                ValidateCondition(state, children[i], scope, ruleId, $"{path}.children[{i}]", depth + 1);
        }
    }

    /// <summary>
    /// 校验比较节点：检查左右表达式非空、容差为非负且只用于 Equal/NotEqual。
    /// </summary>
    private static void ValidateComparison(
        ValidationState state,
        ComparisonNode comparison,
        IReadOnlySet<string> scope,
        string? ruleId,
        string path,
        int depth)
    {
        if (comparison.Tolerance is { } tolerance)
        {
            if (tolerance < 0)
            {
                state.Add(
                    "comparison.tolerance.negative",
                    "Comparison tolerance must be >= 0.",
                    ruleId,
                    $"{path}.tolerance");
            }

            if (comparison.Operator is not (ComparisonOperator.Equal or ComparisonOperator.NotEqual))
            {
                state.Add(
                    "comparison.tolerance.unsupportedOperator",
                    $"Comparison tolerance is only supported for Equal/NotEqual but operator was '{comparison.Operator}'.",
                    ruleId,
                    $"{path}.tolerance");
            }
        }

        if (comparison.Left is null)
            state.Add("comparison.left.null", "Comparison requires a left expression.", ruleId, $"{path}.left");
        else
            ValidateValue(state, comparison.Left, scope, ruleId, $"{path}.left", depth + 1);

        if (comparison.Right is null)
            state.Add("comparison.right.null", "Comparison requires a right expression.", ruleId, $"{path}.right");
        else
            ValidateValue(state, comparison.Right, scope, ruleId, $"{path}.right", depth + 1);
    }

    /// <summary>
    /// 校验只有一个值参数的谓词节点（Exists/IsMissing/IsNull/IsEmpty）。
    /// </summary>
    private static void ValidateUnaryValue(
        ValidationState state,
        ValueExpression? value,
        IReadOnlySet<string> scope,
        string? ruleId,
        string path,
        int depth,
        string nullCode)
    {
        if (value is null)
            state.Add(nullCode, "Predicate requires a value expression.", ruleId, $"{path}.value");
        else
            ValidateValue(state, value, scope, ruleId, $"{path}.value", depth + 1);
    }

    /// <summary>
    /// 校验 Any/All 量词：集合表达式在外层作用域求值，谓词在加入 itemVariable 的新作用域中校验。
    /// </summary>
    private static void ValidateQuantifier(
        ValidationState state,
        ValueExpression? collection,
        string? itemVariable,
        ConditionNode? predicate,
        IReadOnlySet<string> scope,
        string? ruleId,
        string path,
        int depth)
    {
        if (collection is null)
            state.Add("quantifier.collection.null", "Quantifier requires a collection expression.", ruleId, $"{path}.collection");
        else
            ValidateValue(state, collection, scope, ruleId, $"{path}.collection", depth + 1);

        if (string.IsNullOrWhiteSpace(itemVariable))
        {
            state.Add("quantifier.itemVariable.empty", "Quantifier item variable must not be empty.", ruleId, $"{path}.itemVariable");
        }

        if (predicate is null)
        {
            state.Add("quantifier.predicate.null", "Quantifier requires a predicate condition.", ruleId, $"{path}.predicate");
            return;
        }

        var innerScope = AddScope(scope, itemVariable);
        ValidateCondition(state, predicate, innerScope, ruleId, $"{path}.predicate", depth + 1);
    }

    /// <summary>
    /// 校验条件层 let 绑定：绑定值在外层作用域校验，主体在加入绑定名的新作用域校验。
    /// </summary>
    private static void ValidateLetCondition(
        ValidationState state,
        LetNode let,
        IReadOnlySet<string> scope,
        string? ruleId,
        string path,
        int depth)
    {
        if (string.IsNullOrWhiteSpace(let.Name))
            state.Add("let.name.empty", "Let variable name must not be empty.", ruleId, $"{path}.name");

        if (let.Value is null)
            state.Add("let.value.null", "Let node requires a value expression.", ruleId, $"{path}.value");
        else
            ValidateValue(state, let.Value, scope, ruleId, $"{path}.value", depth + 1);

        if (let.Body is null)
        {
            state.Add("let.body.null", "Let node requires a body condition.", ruleId, $"{path}.body");
            return;
        }

        var innerScope = AddScope(scope, let.Name);
        ValidateCondition(state, let.Body, innerScope, ruleId, $"{path}.body", depth + 1);
    }

    /// <summary>
    /// 递归校验值表达式：检查字段路径、变量是否在作用域内、函数是否在白名单且参数个数正确。
    /// </summary>
    private static void ValidateValue(
        ValidationState state,
        ValueExpression expression,
        IReadOnlySet<string> scope,
        string? ruleId,
        string path,
        int depth)
    {
        if (!state.EnterNode(ruleId, path, depth))
            return;

        switch (expression)
        {
            case LiteralExpression:
                break;

            case FieldExpression field:
                if (string.IsNullOrWhiteSpace(field.Path))
                    state.Add("field.path.empty", "Field path must not be empty.", ruleId, $"{path}.path");
                break;

            case VariableExpression variable:
                if (string.IsNullOrWhiteSpace(variable.Name))
                {
                    state.Add("variable.name.empty", "Variable name must not be empty.", ruleId, $"{path}.name");
                }
                else if (!scope.Contains(variable.Name))
                {
                    state.Add(
                        "variable.unbound",
                        $"Variable '{variable.Name}' is not bound by an enclosing quantifier or let.",
                        ruleId,
                        $"{path}.name");
                }
                break;

            case FunctionExpression function:
                ValidateFunction(state, function, scope, ruleId, path, depth);
                break;

            case ArithmeticExpression arithmetic:
                if (arithmetic.Left is null)
                    state.Add("arithmetic.left.null", "Arithmetic requires a left operand.", ruleId, $"{path}.left");
                else
                    ValidateValue(state, arithmetic.Left, scope, ruleId, $"{path}.left", depth + 1);

                if (arithmetic.Right is null)
                    state.Add("arithmetic.right.null", "Arithmetic requires a right operand.", ruleId, $"{path}.right");
                else
                    ValidateValue(state, arithmetic.Right, scope, ruleId, $"{path}.right", depth + 1);
                break;

            case UnaryExpression unary:
                if (unary.Operand is null)
                    state.Add("unary.operand.null", "Unary expression requires an operand.", ruleId, $"{path}.operand");
                else
                    ValidateValue(state, unary.Operand, scope, ruleId, $"{path}.operand", depth + 1);
                break;

            case CountExpression count:
                if (count.Collection is null)
                    state.Add("count.collection.null", "Count expression requires a collection.", ruleId, $"{path}.collection");
                else
                    ValidateValue(state, count.Collection, scope, ruleId, $"{path}.collection", depth + 1);

                if (count.Predicate is not null)
                {
                    if (string.IsNullOrWhiteSpace(count.ItemVariable))
                    {
                        state.Add(
                            "count.itemVariable.empty",
                            "Count item variable must not be empty.",
                            ruleId,
                            $"{path}.itemVariable");
                    }

                    var innerScope = AddScope(scope, count.ItemVariable);
                    ValidateCondition(state, count.Predicate, innerScope, ruleId, $"{path}.predicate", depth + 1);
                }
                break;

            case IfExpression ifExpression:
                if (ifExpression.Condition is null)
                    state.Add("if.condition.null", "If expression requires a condition.", ruleId, $"{path}.condition");
                else
                    ValidateCondition(state, ifExpression.Condition, scope, ruleId, $"{path}.condition", depth + 1);

                if (ifExpression.Then is null)
                    state.Add("if.then.null", "If expression requires a Then branch.", ruleId, $"{path}.then");
                else
                    ValidateValue(state, ifExpression.Then, scope, ruleId, $"{path}.then", depth + 1);

                if (ifExpression.Else is null)
                    state.Add("if.else.null", "If expression requires an Else branch.", ruleId, $"{path}.else");
                else
                    ValidateValue(state, ifExpression.Else, scope, ruleId, $"{path}.else", depth + 1);
                break;

            case LetExpression letExpression:
                if (string.IsNullOrWhiteSpace(letExpression.Name))
                    state.Add("let.name.empty", "Let variable name must not be empty.", ruleId, $"{path}.name");

                if (letExpression.Value is null)
                    state.Add("let.value.null", "Let expression requires a value expression.", ruleId, $"{path}.value");
                else
                    ValidateValue(state, letExpression.Value, scope, ruleId, $"{path}.value", depth + 1);

                if (letExpression.Body is null)
                {
                    state.Add("let.body.null", "Let expression requires a body expression.", ruleId, $"{path}.body");
                    break;
                }

                var bodyScope = AddScope(scope, letExpression.Name);
                ValidateValue(state, letExpression.Body, bodyScope, ruleId, $"{path}.body", depth + 1);
                break;

            case IndexExpression indexExpression:
                if (indexExpression.Collection is null)
                    state.Add("index.collection.null", "Index expression requires a collection.", ruleId, $"{path}.collection");
                else
                    ValidateValue(state, indexExpression.Collection, scope, ruleId, $"{path}.collection", depth + 1);

                if (indexExpression.Index is null)
                    state.Add("index.index.null", "Index expression requires an index/key.", ruleId, $"{path}.index");
                else
                    ValidateValue(state, indexExpression.Index, scope, ruleId, $"{path}.index", depth + 1);
                break;

            case ListExpression listExpression:
                if (listExpression.Items is null)
                {
                    state.Add("list.items.null", "List expression requires an items array.", ruleId, $"{path}.items");
                    break;
                }

                for (var i = 0; i < listExpression.Items.Count; i++)
                {
                    if (listExpression.Items[i] is null)
                        state.Add("list.item.null", "List item must not be null.", ruleId, $"{path}.items[{i}]");
                    else
                        ValidateValue(state, listExpression.Items[i], scope, ruleId, $"{path}.items[{i}]", depth + 1);
                }
                break;

            case MapExpression mapExpression:
                ValidateScopedValueTransform(
                    state,
                    mapExpression.Collection,
                    mapExpression.ItemVariable,
                    mapExpression.Body,
                    scope,
                    ruleId,
                    path,
                    depth,
                    "map");
                break;

            case FilterExpression filterExpression:
                ValidateScopedFilter(
                    state,
                    filterExpression.Collection,
                    filterExpression.ItemVariable,
                    filterExpression.Predicate,
                    scope,
                    ruleId,
                    path,
                    depth);
                break;

            case SwitchExpression switchExpression:
                if (switchExpression.Discriminant is null)
                    state.Add("switch.discriminant.null", "Switch expression requires a discriminant.", ruleId, $"{path}.discriminant");
                else
                    ValidateValue(state, switchExpression.Discriminant, scope, ruleId, $"{path}.discriminant", depth + 1);

                if (switchExpression.Cases is null)
                {
                    state.Add("switch.cases.null", "Switch expression requires a cases array.", ruleId, $"{path}.cases");
                }
                else
                {
                    for (var i = 0; i < switchExpression.Cases.Count; i++)
                    {
                        var switchCase = switchExpression.Cases[i];
                        var casePath = $"{path}.cases[{i}]";
                        if (switchCase is null)
                        {
                            state.Add("switch.case.null", "Switch case must not be null.", ruleId, casePath);
                            continue;
                        }

                        if (switchCase.When is null)
                            state.Add("switch.when.null", "Switch case requires a When expression.", ruleId, $"{casePath}.when");
                        else
                            ValidateValue(state, switchCase.When, scope, ruleId, $"{casePath}.when", depth + 1);

                        if (switchCase.Then is null)
                            state.Add("switch.then.null", "Switch case requires a Then expression.", ruleId, $"{casePath}.then");
                        else
                            ValidateValue(state, switchCase.Then, scope, ruleId, $"{casePath}.then", depth + 1);
                    }
                }

                if (switchExpression.Default is not null)
                    ValidateValue(state, switchExpression.Default, scope, ruleId, $"{path}.default", depth + 1);
                break;

            default:
                state.Add(
                    "value.unsupported",
                    $"Unsupported value expression type '{expression.GetType().Name}'.",
                    ruleId,
                    path);
                break;
        }
    }

    /// <summary>
    /// 校验带 item 变量的映射表达式：集合在外层作用域校验，主体表达式在加入 itemVariable 的作用域校验。
    /// </summary>
    private static void ValidateScopedValueTransform(
        ValidationState state,
        ValueExpression? collection,
        string? itemVariable,
        ValueExpression? body,
        IReadOnlySet<string> scope,
        string? ruleId,
        string path,
        int depth,
        string nodeName)
    {
        if (collection is null)
            state.Add($"{nodeName}.collection.null", $"'{nodeName}' expression requires a collection.", ruleId, $"{path}.collection");
        else
            ValidateValue(state, collection, scope, ruleId, $"{path}.collection", depth + 1);

        if (string.IsNullOrWhiteSpace(itemVariable))
            state.Add($"{nodeName}.itemVariable.empty", $"'{nodeName}' item variable must not be empty.", ruleId, $"{path}.itemVariable");

        if (body is null)
        {
            state.Add($"{nodeName}.body.null", $"'{nodeName}' expression requires a body.", ruleId, $"{path}.body");
            return;
        }

        var innerScope = AddScope(scope, itemVariable);
        ValidateValue(state, body, innerScope, ruleId, $"{path}.body", depth + 1);
    }

    /// <summary>
    /// 校验带 item 变量的过滤表达式：集合在外层作用域校验，谓词条件在加入 itemVariable 的作用域校验。
    /// </summary>
    private static void ValidateScopedFilter(
        ValidationState state,
        ValueExpression? collection,
        string? itemVariable,
        ConditionNode? predicate,
        IReadOnlySet<string> scope,
        string? ruleId,
        string path,
        int depth)
    {
        if (collection is null)
            state.Add("filter.collection.null", "Filter expression requires a collection.", ruleId, $"{path}.collection");
        else
            ValidateValue(state, collection, scope, ruleId, $"{path}.collection", depth + 1);

        if (string.IsNullOrWhiteSpace(itemVariable))
            state.Add("filter.itemVariable.empty", "Filter item variable must not be empty.", ruleId, $"{path}.itemVariable");

        if (predicate is null)
        {
            state.Add("filter.predicate.null", "Filter expression requires a predicate.", ruleId, $"{path}.predicate");
            return;
        }

        var innerScope = AddScope(scope, itemVariable);
        ValidateCondition(state, predicate, innerScope, ruleId, $"{path}.predicate", depth + 1);
    }

    /// <summary>
    /// 校验函数表达式：名称必须在白名单内、参数个数必须在允许范围内，并递归校验每个参数。
    /// </summary>
    private static void ValidateFunction(
        ValidationState state,
        FunctionExpression function,
        IReadOnlySet<string> scope,
        string? ruleId,
        string path,
        int depth)
    {
        if (!BuiltinFunctions.TryGetArity(function.Name, out var minArgs, out var maxArgs))
        {
            state.Add(
                "function.unknown",
                $"Unknown function '{function.Name}'.",
                ruleId,
                $"{path}.name");
        }
        else if (function.Arguments is null)
        {
            state.Add("function.arguments.null", $"Function '{function.Name}' requires an arguments array.", ruleId, $"{path}.arguments");
        }
        else if (function.Arguments.Count < minArgs || function.Arguments.Count > maxArgs)
        {
            var expected = minArgs == maxArgs ? $"{minArgs}" : $"{minArgs}..{maxArgs}";
            state.Add(
                "function.arity",
                $"Function '{function.Name}' expects {expected} argument(s) but received {function.Arguments.Count}.",
                ruleId,
                $"{path}.arguments");
        }

        if (function.Arguments is null)
            return;

        for (var i = 0; i < function.Arguments.Count; i++)
        {
            if (function.Arguments[i] is null)
                state.Add("function.argument.null", "Function argument must not be null.", ruleId, $"{path}.arguments[{i}]");
            else
                ValidateValue(state, function.Arguments[i], scope, ruleId, $"{path}.arguments[{i}]", depth + 1);
        }
    }

    /// <summary>
    /// 在不可变作用域集合基础上加入新变量名，返回新的作用域集合。
    /// </summary>
    private static IReadOnlySet<string> AddScope(IReadOnlySet<string> scope, string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return scope;

        var expanded = new HashSet<string>(scope, StringComparer.OrdinalIgnoreCase) { name };
        return expanded;
    }

    /// <summary>
    /// 校验过程中的可收集状态：问题列表、单规则节点计数与深度/节点超限去重标记。
    /// </summary>
    private sealed class ValidationState
    {
        private readonly RuleSetValidationOptions _options;
        private readonly List<RuleSetValidationIssue> _issues = new();
        private int _nodesInCurrentRule;
        private bool _nodeLimitReported;
        private bool _depthLimitReported;

        /// <summary>保存本次校验使用的限制配置。</summary>
        public ValidationState(RuleSetValidationOptions options)
        {
            _options = options;
        }

        /// <summary>追加一条校验问题。</summary>
        public void Add(string code, string message, string? ruleId = null, string? path = null)
            => _issues.Add(new RuleSetValidationIssue(code, message, ruleId, path));

        /// <summary>
        /// 记录进入一个 AST 节点并检查深度与单规则节点预算；超限时返回 false 以停止继续展开。
        /// </summary>
        public bool EnterNode(string? ruleId, string path, int depth)
        {
            if (depth > _options.MaxDepth)
            {
                if (!_depthLimitReported)
                {
                    _depthLimitReported = true;
                    Add(
                        "limit.depth",
                        $"Expression depth exceeds limit {_options.MaxDepth}.",
                        ruleId,
                        path);
                }

                return false;
            }

            _nodesInCurrentRule++;
            if (_nodesInCurrentRule > _options.MaxNodesPerRule)
            {
                if (!_nodeLimitReported)
                {
                    _nodeLimitReported = true;
                    Add(
                        "limit.nodes",
                        $"Rule expression node count exceeds limit {_options.MaxNodesPerRule}.",
                        ruleId,
                        path);
                }

                return false;
            }

            return true;
        }

        /// <summary>开始校验下一条规则时重置单规则节点计数与超限标记。</summary>
        public void ResetRuleNodeBudget()
        {
            _nodesInCurrentRule = 0;
            _nodeLimitReported = false;
            _depthLimitReported = false;
        }

        /// <summary>把收集到的问题包装为不可变校验结果。</summary>
        public RuleSetValidationResult ToResult() => new(_issues.ToArray());
    }
}
