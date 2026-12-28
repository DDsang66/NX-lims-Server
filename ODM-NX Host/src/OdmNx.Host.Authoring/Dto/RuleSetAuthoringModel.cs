using OdmNx.ParamEngine.Core.Evaluation;
using OdmNx.ParamEngine.Core.Expressions;

namespace OdmNx.Host.Authoring.Dto;

/// <summary>
/// 结构化规则编写模型：以 Core AST 为强类型目标，由 DTO/Builder 入口编译为 RuleSetSnapshot。
/// 保留 Version / SchemaVersion / Rules 外层结构，便于作为 StructuredDtoJson 源回显编辑。
/// </summary>
public sealed record RuleSetAuthoringModel
{
    public string Version { get; init; } = string.Empty;

    public string SchemaVersion { get; init; } = RuleSetSnapshot.CurrentSchemaVersion;

    public IReadOnlyList<RuleAuthoringModel> Rules { get; init; } = Array.Empty<RuleAuthoringModel>();

    /// <summary>转换为 Core RuleSetSnapshot。</summary>
    public RuleSetSnapshot ToSnapshot()
        => new()
        {
            Version = Version,
            SchemaVersion = SchemaVersion,
            Rules = Rules.Select(rule => new RuleDefinition
            {
                RuleId = rule.RuleId,
                Priority = rule.Priority,
                IsActive = rule.IsActive,
                StopOnMatch = rule.StopOnMatch,
                Condition = rule.Condition,
                Actions = rule.Actions
            }).ToArray()
        };
}

/// <summary>结构化单条规则模型。</summary>
public sealed record RuleAuthoringModel
{
    public string RuleId { get; init; } = string.Empty;

    public int Priority { get; init; }

    public bool IsActive { get; init; } = true;

    public bool StopOnMatch { get; init; }

    public ConditionNode Condition { get; init; } = new AndNode(Array.Empty<ConditionNode>());

    public IReadOnlyList<AssignAction> Actions { get; init; } = Array.Empty<AssignAction>();
}

/// <summary>条件表达式构建辅助。</summary>
public static class ConditionAuthoring
{
    public static AndNode And(params ConditionNode[] children) => new(children);
    public static AndNode And(IEnumerable<ConditionNode> children) => new(children.ToArray());
    public static OrNode Or(params ConditionNode[] children) => new(children);
    public static OrNode Or(IEnumerable<ConditionNode> children) => new(children.ToArray());
    public static NotNode Not(ConditionNode child) => new(child);

    public static ComparisonNode Equal(ValueExpression left, ValueExpression right, decimal? tolerance = null, bool caseSensitive = false)
        => Compare(left, ComparisonOperator.Equal, right, tolerance, caseSensitive);

    public static ComparisonNode NotEqual(ValueExpression left, ValueExpression right, decimal? tolerance = null, bool caseSensitive = false)
        => Compare(left, ComparisonOperator.NotEqual, right, tolerance, caseSensitive);

    public static ComparisonNode GreaterThan(ValueExpression left, ValueExpression right)
        => Compare(left, ComparisonOperator.GreaterThan, right);

    public static ComparisonNode GreaterThanOrEqual(ValueExpression left, ValueExpression right)
        => Compare(left, ComparisonOperator.GreaterThanOrEqual, right);

    public static ComparisonNode LessThan(ValueExpression left, ValueExpression right)
        => Compare(left, ComparisonOperator.LessThan, right);

    public static ComparisonNode LessThanOrEqual(ValueExpression left, ValueExpression right)
        => Compare(left, ComparisonOperator.LessThanOrEqual, right);

    public static ComparisonNode Compare(
        ValueExpression left,
        ComparisonOperator @operator,
        ValueExpression right,
        decimal? tolerance = null,
        bool caseSensitive = false)
        => new(left, @operator, right) { Tolerance = tolerance, CaseSensitive = caseSensitive };

    public static InNode In(ValueExpression value, params ValueExpression[] values)
        => new(value, values);

    public static ExistsNode Exists(ValueExpression value) => new(value);
    public static IsMissingNode IsMissing(ValueExpression value) => new(value);
    public static IsNullNode IsNull(ValueExpression value) => new(value);
    public static IsEmptyNode IsEmpty(ValueExpression value) => new(value);

    public static AnyNode Any(ValueExpression collection, string itemVariable, ConditionNode predicate)
        => new(collection, itemVariable, predicate);

    public static AllNode All(ValueExpression collection, string itemVariable, ConditionNode predicate)
        => new(collection, itemVariable, predicate);

    public static BetweenNode Between(
        ValueExpression value,
        ValueExpression lower,
        ValueExpression upper,
        bool includeLower = true,
        bool includeUpper = true)
        => new(value, lower, upper, includeLower, includeUpper);

    public static LetNode Let(string name, ValueExpression value, ConditionNode body)
        => new(name, value, body);
}

/// <summary>值表达式构建辅助。</summary>
public static class ValueAuthoring
{
    public static LiteralExpression Literal(object? value) => new(value);
    public static FieldExpression Field(string path) => new(path);
    public static VariableExpression Variable(string name) => new(name);

    public static FunctionExpression Function(string name, params ValueExpression[] arguments)
        => new(name, arguments);

    public static ArithmeticExpression Arithmetic(
        ArithmeticOperator @operator,
        ValueExpression left,
        ValueExpression right)
        => new(@operator, left, right);

    public static UnaryExpression Negate(ValueExpression operand)
        => new(UnaryOperator.Negate, operand);

    public static CountExpression Count(
        ValueExpression collection,
        string itemVariable = "item",
        ConditionNode? predicate = null)
        => new(collection, itemVariable, predicate);

    public static IfExpression If(ConditionNode condition, ValueExpression then, ValueExpression @else)
        => new(condition, then, @else);

    public static LetExpression Let(string name, ValueExpression value, ValueExpression body)
        => new(name, value, body);

    public static IndexExpression Index(ValueExpression collection, ValueExpression index)
        => new(collection, index);

    public static ListExpression List(params ValueExpression[] items) => new(items);

    public static MapExpression Map(ValueExpression collection, string itemVariable, ValueExpression body)
        => new(collection, itemVariable, body);

    public static FilterExpression Filter(ValueExpression collection, string itemVariable, ConditionNode predicate)
        => new(collection, itemVariable, predicate);

    public static SwitchExpression Switch(
        ValueExpression discriminant,
        IEnumerable<SwitchCase> cases,
        ValueExpression? @default = null)
        => new(discriminant, cases.ToArray(), @default);

    public static SwitchCase Case(ValueExpression when, ValueExpression then) => new(when, then);
}

/// <summary>动作构建辅助。</summary>
public static class ActionAuthoring
{
    public static AssignAction Assign(
        string targetParameter,
        ValueExpression value,
        bool isRequired = false,
        object? defaultValue = null)
        => new()
        {
            TargetParameter = targetParameter,
            Value = value,
            IsRequired = isRequired,
            DefaultValue = defaultValue
        };
}

/// <summary>简洁的规则集 Builder。</summary>
public static class RuleSetAuthoringBuilder
{
    /// <summary>创建规则集构建器。</summary>
    public static RuleSetAuthoringModelBuilder RuleSet(string version, string schemaVersion = RuleSetSnapshot.CurrentSchemaVersion)
        => new(version, schemaVersion);
}

/// <summary>规则集 Builder 实现。</summary>
public sealed class RuleSetAuthoringModelBuilder
{
    private readonly string _version;
    private readonly string _schemaVersion;
    private readonly List<RuleAuthoringModel> _rules = new();

    internal RuleSetAuthoringModelBuilder(string version, string schemaVersion)
    {
        _version = version;
        _schemaVersion = schemaVersion;
    }

    /// <summary>添加一条规则。</summary>
    public RuleSetAuthoringModelBuilder Rule(
        string ruleId,
        int priority,
        Action<RuleAuthoringRuleBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        var builder = new RuleAuthoringRuleBuilder(ruleId, priority);
        configure(builder);
        _rules.Add(builder.Build());
        return this;
    }

    /// <summary>直接添加规则模型。</summary>
    public RuleSetAuthoringModelBuilder AddRule(RuleAuthoringModel rule)
    {
        ArgumentNullException.ThrowIfNull(rule);
        _rules.Add(rule);
        return this;
    }

    public RuleSetAuthoringModel Build()
        => new() { Version = _version, SchemaVersion = _schemaVersion, Rules = _rules.ToArray() };
}

/// <summary>单条规则 Builder。</summary>
public sealed class RuleAuthoringRuleBuilder
{
    private readonly string _ruleId;
    private readonly int _priority;
    private bool _isActive = true;
    private bool _stopOnMatch;
    private ConditionNode _condition = new AndNode(Array.Empty<ConditionNode>());
    private readonly List<AssignAction> _actions = new();

    internal RuleAuthoringRuleBuilder(string ruleId, int priority)
    {
        _ruleId = ruleId;
        _priority = priority;
    }

    public RuleAuthoringRuleBuilder Active(bool isActive = true)
    {
        _isActive = isActive;
        return this;
    }

    public RuleAuthoringRuleBuilder StopOnMatch(bool stopOnMatch = true)
    {
        _stopOnMatch = stopOnMatch;
        return this;
    }

    public RuleAuthoringRuleBuilder When(ConditionNode condition)
    {
        _condition = condition ?? throw new ArgumentNullException(nameof(condition));
        return this;
    }

    public RuleAuthoringRuleBuilder Then(params AssignAction[] actions)
    {
        ArgumentNullException.ThrowIfNull(actions);
        _actions.AddRange(actions);
        return this;
    }

    public RuleAuthoringModel Build()
        => new()
        {
            RuleId = _ruleId,
            Priority = _priority,
            IsActive = _isActive,
            StopOnMatch = _stopOnMatch,
            Condition = _condition,
            Actions = _actions.ToArray()
        };
}
