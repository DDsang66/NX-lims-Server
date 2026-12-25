using System.Text.Json.Serialization;

namespace OdmNx.ParamEngine.Core.Expressions;

/// <summary>
/// Version 1 expression tree for parameter rules.
/// The tree is immutable and contains no host-system (NX-lims/ODM) types.
///
/// Two layers are kept separate:
/// - value expressions (see <see cref="ValueExpression"/>), which produce values;
/// - condition nodes below, which produce True/False/Unknown.
/// Rule actions are modeled by OdmNx.ParamEngine.Core.Evaluation.AssignAction.
/// </summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "$type")]
[JsonDerivedType(typeof(AndNode), "and")]
[JsonDerivedType(typeof(OrNode), "or")]
[JsonDerivedType(typeof(NotNode), "not")]
[JsonDerivedType(typeof(ComparisonNode), "comparison")]
[JsonDerivedType(typeof(InNode), "in")]
[JsonDerivedType(typeof(ExistsNode), "exists")]
[JsonDerivedType(typeof(IsMissingNode), "isMissing")]
[JsonDerivedType(typeof(IsNullNode), "isNull")]
[JsonDerivedType(typeof(IsEmptyNode), "isEmpty")]
[JsonDerivedType(typeof(AnyNode), "any")]
[JsonDerivedType(typeof(AllNode), "all")]
[JsonDerivedType(typeof(BetweenNode), "between")]
[JsonDerivedType(typeof(LetNode), "let")]
public abstract record ConditionNode;

public sealed record AndNode(IReadOnlyList<ConditionNode> Children) : ConditionNode;

public sealed record OrNode(IReadOnlyList<ConditionNode> Children) : ConditionNode;

public sealed record NotNode(ConditionNode Child) : ConditionNode;

/// <summary>
/// 比较条件节点。可选 <see cref="Tolerance"/> 仅用于数值的 Equal/NotEqual：
/// 当 |Left - Right| &lt;= Tolerance 时视为相等；其余操作符或非数值操作数会得到 Unknown。
/// </summary>
public sealed record ComparisonNode(
    ValueExpression Left,
    ComparisonOperator Operator,
    ValueExpression Right) : ConditionNode
{
    /// <summary>
    /// 数值比较容差（绝对值，必须 &gt;= 0）；为 null 时执行严格比较。
    /// </summary>
    public decimal? Tolerance { get; init; }

    /// <summary>
    /// 字符串比较是否大小写敏感；默认 false（忽略大小写）。
    /// 影响字符串 Equal/NotEqual、Contains/StartsWith/EndsWith 与 Regex。
    /// </summary>
    public bool CaseSensitive { get; init; }
}

public sealed record InNode(
    ValueExpression Value,
    IReadOnlyList<ValueExpression> Values) : ConditionNode;

/// <summary>Field/value resolves and is not null.</summary>
public sealed record ExistsNode(ValueExpression Value) : ConditionNode;

/// <summary>Field path does not exist in the context.</summary>
public sealed record IsMissingNode(ValueExpression Value) : ConditionNode;

/// <summary>Field path exists and its value is null.</summary>
public sealed record IsNullNode(ValueExpression Value) : ConditionNode;

/// <summary>Value is null, whitespace, or an empty collection.</summary>
public sealed record IsEmptyNode(ValueExpression Value) : ConditionNode;

/// <summary>Returns True when at least one item satisfies the predicate.</summary>
public sealed record AnyNode(
    ValueExpression Collection,
    string ItemVariable,
    ConditionNode Predicate) : ConditionNode;

/// <summary>Returns True when every item satisfies the predicate (vacuously True for empty collections).</summary>
public sealed record AllNode(
    ValueExpression Collection,
    string ItemVariable,
    ConditionNode Predicate) : ConditionNode;

/// <summary>
/// 区间条件：判断 <paramref name="Value"/> 是否位于 <paramref name="Lower"/> 与 <paramref name="Upper"/> 之间。
/// 默认两端包含；任一操作数未解析或无法比较时返回 Unknown。
/// </summary>
public sealed record BetweenNode(
    ValueExpression Value,
    ValueExpression Lower,
    ValueExpression Upper,
    bool IncludeLower = true,
    bool IncludeUpper = true) : ConditionNode;

/// <summary>
/// 条件层局部变量绑定：先求值 <paramref name="Value"/>，失败时条件为 Unknown；
/// 成功后绑定 <paramref name="Name"/> 并求值 <paramref name="Body"/>。
/// </summary>
public sealed record LetNode(
    string Name,
    ValueExpression Value,
    ConditionNode Body) : ConditionNode;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ComparisonOperator
{
    Equal,
    NotEqual,
    GreaterThan,
    GreaterThanOrEqual,
    LessThan,
    LessThanOrEqual,
    Contains,
    StartsWith,
    EndsWith,
    Regex
}
