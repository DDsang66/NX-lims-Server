using System.Text;
using System.Text.Json;
using System.Globalization;
using OdmNx.ParamEngine.Core.Evaluation;
using OdmNx.ParamEngine.Core.Expressions;

namespace OdmNx.ParamEngine.Core.Explanation;

/// <summary>
/// 把条件/值表达式树转换为确定性的人类可读文本，用于规则展示、审核、迁移差异对比和日志定位。
/// 描述结果只依赖 AST 结构，不求值、不访问上下文，也不包含任何宿主数据。
/// </summary>
public static class ExpressionDescriber
{
    /// <summary>
    /// 生成条件节点的可读表达式，例如 <c>(FiberDominantType == "Synthetic" AND FiberContent.Polyester &gt;= 50)</c>。
    /// </summary>
    public static string Describe(ConditionNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        return DescribeCondition(node);
    }

    /// <summary>
    /// 生成值表达式的可读表达式，例如 <c>dateadd(BaseDate, 30, "days")</c> 或 <c>Items[0]</c>。
    /// </summary>
    public static string Describe(ValueExpression expression)
    {
        ArgumentNullException.ThrowIfNull(expression);
        return DescribeValue(expression);
    }

    /// <summary>
    /// 按条件节点类型递归生成可读文本；逻辑节点使用括号保持优先级明确。
    /// </summary>
    private static string DescribeCondition(ConditionNode node)
    {
        return node switch
        {
            AndNode and => "(" + string.Join(" AND ", (and.Children ?? Array.Empty<ConditionNode>())
                .Select(child => child is null ? "<null>" : DescribeCondition(child))) + ")",
            OrNode or => "(" + string.Join(" OR ", (or.Children ?? Array.Empty<ConditionNode>())
                .Select(child => child is null ? "<null>" : DescribeCondition(child))) + ")",
            NotNode not => $"NOT({(not.Child is null ? "<null>" : DescribeCondition(not.Child))})",
            ComparisonNode comparison => DescribeComparison(comparison),
            InNode @in => $"{DescribeValueOrNull(@in.Value)} IN ({string.Join(", ", (@in.Values ?? Array.Empty<ValueExpression>())
                .Select(value => value is null ? "<null>" : DescribeValue(value)))})",
            ExistsNode exists => $"Exists({DescribeValueOrNull(exists.Value)})",
            IsMissingNode isMissing => $"IsMissing({DescribeValueOrNull(isMissing.Value)})",
            IsNullNode isNull => $"IsNull({DescribeValueOrNull(isNull.Value)})",
            IsEmptyNode isEmpty => $"IsEmpty({DescribeValueOrNull(isEmpty.Value)})",
            AnyNode any => $"Any({DescribeValueOrNull(any.Collection)}, {any.ItemVariable} => {DescribeConditionOrNull(any.Predicate)})",
            AllNode all => $"All({DescribeValueOrNull(all.Collection)}, {all.ItemVariable} => {DescribeConditionOrNull(all.Predicate)})",
            BetweenNode between => DescribeBetween(between),
            LetNode let => $"Let {let.Name} = {DescribeValueOrNull(let.Value)} IN {DescribeConditionOrNull(let.Body)}",
            _ => $"<{node.GetType().Name}>"
        };
    }

    /// <summary>
    /// 生成比较节点文本，按需要在末尾附加容差与大小写敏感标记。
    /// </summary>
    private static string DescribeComparison(ComparisonNode comparison)
    {
        var op = OperatorText(comparison.Operator);
        var builder = new StringBuilder();
        builder.Append(DescribeValueOrNull(comparison.Left));
        builder.Append(' ');
        builder.Append(op);
        builder.Append(' ');
        builder.Append(DescribeValueOrNull(comparison.Right));

        if (comparison.Tolerance is { } tolerance)
        {
            builder.Append(" ±");
            builder.Append(tolerance.ToString(CultureInfo.InvariantCulture));
        }

        if (comparison.CaseSensitive)
            builder.Append(" [case-sensitive]");

        return builder.ToString();
    }

    /// <summary>
    /// 生成区间节点文本，按开闭边界选择 &lt;/&lt;= 与 &gt;/&gt;= 符号。
    /// </summary>
    private static string DescribeBetween(BetweenNode between)
    {
        var lowerText = DescribeValueOrNull(between.Lower);
        var valueText = DescribeValueOrNull(between.Value);
        var upperText = DescribeValueOrNull(between.Upper);
        var lowerOperator = between.IncludeLower ? ">=" : ">";
        var upperOperator = between.IncludeUpper ? "<=" : "<";
        return $"({lowerText} {lowerOperator} {valueText} {upperOperator} {upperText})";
    }

    /// <summary>
    /// 按值表达式类型递归生成可读文本。
    /// </summary>
    private static string DescribeValue(ValueExpression expression)
    {
        return expression switch
        {
            LiteralExpression literal => DescribeLiteral(literal.Value),
            FieldExpression field => field.Path,
            VariableExpression variable => variable.Name,
            FunctionExpression function =>
                DescribeFunction(function.Name, function.Arguments),
            ArithmeticExpression arithmetic =>
                $"({DescribeValueOrNull(arithmetic.Left)} {ArithmeticSymbol(arithmetic.Operator)} {DescribeValueOrNull(arithmetic.Right)})",
            UnaryExpression unary =>
                unary.Operator == UnaryOperator.Negate
                    ? $"-({DescribeValueOrNull(unary.Operand)})"
                    : $"<{unary.Operator}>({DescribeValueOrNull(unary.Operand)})",
            CountExpression count => DescribeCount(count),
            IfExpression ifExpression =>
                $"If({DescribeConditionOrNull(ifExpression.Condition)}, {DescribeValueOrNull(ifExpression.Then)}, {DescribeValueOrNull(ifExpression.Else)})",
            LetExpression let =>
                $"Let {let.Name} = {DescribeValueOrNull(let.Value)} IN {DescribeValueOrNull(let.Body)}",
            IndexExpression index =>
                $"{DescribeValueOrNull(index.Collection)}[{DescribeValueOrNull(index.Index)}]",
            ListExpression list => "[" + string.Join(", ", (list.Items ?? Array.Empty<ValueExpression>())
                .Select(item => item is null ? "<null>" : DescribeValue(item))) + "]",
            MapExpression map =>
                $"Map({DescribeValueOrNull(map.Collection)}, {map.ItemVariable} => {DescribeValueOrNull(map.Body)})",
            FilterExpression filter =>
                $"Filter({DescribeValueOrNull(filter.Collection)}, {filter.ItemVariable} => {DescribeConditionOrNull(filter.Predicate)})",
            SwitchExpression switchExpression => DescribeSwitch(switchExpression),
            _ => $"<{expression.GetType().Name}>"
        };
    }

    /// <summary>
    /// 生成函数调用文本；当函数名缺失时仍输出可定位的占位符。
    /// </summary>
    private static string DescribeFunction(string? name, IReadOnlyList<ValueExpression>? arguments)
    {
        var functionName = string.IsNullOrWhiteSpace(name) ? "<function>" : name;
        var args = (arguments ?? Array.Empty<ValueExpression>())
            .Select(argument => argument is null ? "<null>" : DescribeValue(argument));
        return $"{functionName}({string.Join(", ", args)})";
    }

    /// <summary>
    /// 生成 Count 表达式文本，带谓词时使用 lambda 风格表达局部变量。
    /// </summary>
    private static string DescribeCount(CountExpression count)
    {
        var collection = DescribeValueOrNull(count.Collection);
        return count.Predicate is null
            ? $"Count({collection})"
            : $"Count({collection}, {count.ItemVariable} => {DescribeCondition(count.Predicate)})";
    }

    /// <summary>
    /// 生成 Switch 表达式文本，包含全部 case 与可选默认分支。
    /// </summary>
    private static string DescribeSwitch(SwitchExpression switchExpression)
    {
        var builder = new StringBuilder();
        builder.Append("Switch(");
        builder.Append(DescribeValueOrNull(switchExpression.Discriminant));
        builder.Append(") { ");

        var cases = switchExpression.Cases ?? Array.Empty<SwitchCase>();
        foreach (var switchCase in cases)
        {
            if (switchCase is null)
            {
                builder.Append("<null>; ");
                continue;
            }

            builder.Append(DescribeValueOrNull(switchCase.When));
            builder.Append(" => ");
            builder.Append(DescribeValueOrNull(switchCase.Then));
            builder.Append("; ");
        }

        if (switchExpression.Default is not null)
        {
            builder.Append("_ => ");
            builder.Append(DescribeValueOrNull(switchExpression.Default));
            builder.Append("; ");
        }

        builder.Append('}');
        return builder.ToString();
    }

    /// <summary>
    /// 生成字面量文本：字符串带转义引号，null 输出 null，其余值使用 invariant JSON 表示。
    /// </summary>
    private static string DescribeLiteral(object? value)
    {
        var normalized = ValueCoercion.Normalize(value);
        if (normalized is null)
            return "null";

        if (normalized is bool boolean)
            return boolean ? "true" : "false";

        try
        {
            return JsonSerializer.Serialize(normalized);
        }
        catch (Exception)
        {
            return ValueCoercion.ToInvariantString(normalized) ?? "null";
        }
    }

    /// <summary>
    /// 描述可能为空的条件子节点，为空时返回占位符，避免生成过程抛异常。
    /// </summary>
    private static string DescribeConditionOrNull(ConditionNode? node)
        => node is null ? "<null>" : DescribeCondition(node);

    /// <summary>
    /// 描述可能为空的值子表达式，为空时返回占位符，便于校验失败规则也能被展示。
    /// </summary>
    private static string DescribeValueOrNull(ValueExpression? expression)
        => expression is null ? "<null>" : DescribeValue(expression);

    /// <summary>
    /// 把比较操作符映射为可读符号/关键词。
    /// </summary>
    private static string OperatorText(ComparisonOperator @operator) => @operator switch
    {
        ComparisonOperator.Equal => "==",
        ComparisonOperator.NotEqual => "!=",
        ComparisonOperator.GreaterThan => ">",
        ComparisonOperator.GreaterThanOrEqual => ">=",
        ComparisonOperator.LessThan => "<",
        ComparisonOperator.LessThanOrEqual => "<=",
        ComparisonOperator.Contains => "CONTAINS",
        ComparisonOperator.StartsWith => "STARTS_WITH",
        ComparisonOperator.EndsWith => "ENDS_WITH",
        ComparisonOperator.Regex => "MATCHES",
        _ => @operator.ToString()
    };

    /// <summary>
    /// 把算术操作符映射为可读符号。
    /// </summary>
    private static string ArithmeticSymbol(ArithmeticOperator @operator) => @operator switch
    {
        ArithmeticOperator.Add => "+",
        ArithmeticOperator.Subtract => "-",
        ArithmeticOperator.Multiply => "*",
        ArithmeticOperator.Divide => "/",
        ArithmeticOperator.Modulo => "%",
        _ => @operator.ToString()
    };
}
