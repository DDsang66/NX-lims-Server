using System.Text.Json.Serialization;

namespace OdmNx.ParamEngine.Core.Expressions;

/// <summary>
/// A value-producing expression. Value expressions are used on both sides of comparisons,
/// inside functions, and as the source of a rule assignment.
/// </summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "$type")]
[JsonDerivedType(typeof(LiteralExpression), "literal")]
[JsonDerivedType(typeof(FieldExpression), "field")]
[JsonDerivedType(typeof(VariableExpression), "variable")]
[JsonDerivedType(typeof(FunctionExpression), "function")]
[JsonDerivedType(typeof(ArithmeticExpression), "arithmetic")]
[JsonDerivedType(typeof(UnaryExpression), "unary")]
[JsonDerivedType(typeof(CountExpression), "count")]
[JsonDerivedType(typeof(IfExpression), "if")]
[JsonDerivedType(typeof(LetExpression), "let")]
[JsonDerivedType(typeof(IndexExpression), "index")]
[JsonDerivedType(typeof(ListExpression), "list")]
[JsonDerivedType(typeof(MapExpression), "map")]
[JsonDerivedType(typeof(FilterExpression), "filter")]
[JsonDerivedType(typeof(SwitchExpression), "switch")]
public abstract record ValueExpression;

public sealed record LiteralExpression(object? Value = null) : ValueExpression;

public sealed record FieldExpression(string Path) : ValueExpression;

/// <summary>Reference to a quantifier-bound variable, e.g. the current item of Any/All/Count.</summary>
public sealed record VariableExpression(string Name) : ValueExpression;

/// <summary>
/// Named deterministic built-in function. Unknown names fail the expression at runtime.
/// v1 built-ins: abs, round, trim, upper, lower, len/length, count, tostring, todecimal, toint, coalesce.
/// </summary>
public sealed record FunctionExpression(
    string Name,
    IReadOnlyList<ValueExpression> Arguments) : ValueExpression;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ArithmeticOperator
{
    Add,
    Subtract,
    Multiply,
    Divide,
    Modulo
}

public sealed record ArithmeticExpression(
    ArithmeticOperator Operator,
    ValueExpression Left,
    ValueExpression Right) : ValueExpression;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum UnaryOperator
{
    Negate
}

public sealed record UnaryExpression(
    UnaryOperator Operator,
    ValueExpression Operand) : ValueExpression;

/// <summary>
/// Counts items in a collection, optionally only those matching <paramref name="Predicate"/>.
/// Missing/unresolved predicates are not counted; Unknown does not count as True.
/// </summary>
public sealed record CountExpression(
    ValueExpression Collection,
    string ItemVariable = "item",
    ConditionNode? Predicate = null) : ValueExpression;

/// <summary>
/// 条件取值表达式：条件为 True 返回 <paramref name="Then"/>，为 False 返回 <paramref name="Else"/>；
/// 条件为 Unknown 时返回 Unknown 状态，由上层条件/动作按未解析处理。
/// </summary>
public sealed record IfExpression(
    ConditionNode Condition,
    ValueExpression Then,
    ValueExpression Else) : ValueExpression;

/// <summary>
/// 局部变量绑定表达式：先求值 <paramref name="Value"/>，再在绑定 <paramref name="Name"/> 的作用域内求值 <paramref name="Body"/>。
/// 用于复用公共子表达式并提升规则可读性；绑定值未解析时直接传播未解析结果。
/// </summary>
public sealed record LetExpression(
    string Name,
    ValueExpression Value,
    ValueExpression Body) : ValueExpression;

/// <summary>
/// 索引/键访问表达式：字典或 JSON 对象按字符串键（忽略大小写）读取；
/// 列表/数组/JSON 数组按非负整数下标读取；字符串按下标返回单个字符。
/// 键或下标不存在时返回 Missing，容器类型不支持时返回 Failed。
/// </summary>
public sealed record IndexExpression(
    ValueExpression Collection,
    ValueExpression Index) : ValueExpression;

/// <summary>
/// 列表构造表达式：按顺序求值每个元素并返回新的 List&lt;object?&gt;；任一元素未解析时传播该未解析结果。
/// </summary>
public sealed record ListExpression(
    IReadOnlyList<ValueExpression> Items) : ValueExpression;

/// <summary>
/// 集合映射表达式：对集合每个元素绑定 <paramref name="ItemVariable"/>，求值 <paramref name="Body"/> 并返回结果列表；
/// 集合为空返回空列表，任一元素映射结果未解析时传播该结果。
/// </summary>
public sealed record MapExpression(
    ValueExpression Collection,
    string ItemVariable,
    ValueExpression Body) : ValueExpression;

/// <summary>
/// 集合过滤表达式：对集合每个元素绑定 <paramref name="ItemVariable"/>，仅保留谓词结果为 True 的元素；
/// Unknown/False 的元素不会进入结果列表。
/// </summary>
public sealed record FilterExpression(
    ValueExpression Collection,
    string ItemVariable,
    ConditionNode Predicate) : ValueExpression;

/// <summary>
/// Switch 分支定义：当 <paramref name="When"/> 与判别值深度相等时返回 <paramref name="Then"/>。
/// </summary>
public sealed record SwitchCase(
    ValueExpression When,
    ValueExpression Then);

/// <summary>
/// 多分支取值表达式：按顺序匹配第一个相等的 case，未命中时使用 <paramref name="Default"/>；
/// 任一 case 的 When 未解析且尚无匹配时返回 Unknown；无默认分支且无匹配返回 Failed。
/// </summary>
public sealed record SwitchExpression(
    ValueExpression Discriminant,
    IReadOnlyList<SwitchCase> Cases,
    ValueExpression? Default = null) : ValueExpression;
