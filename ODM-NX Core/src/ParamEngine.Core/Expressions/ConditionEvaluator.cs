using System.Text.RegularExpressions;
using OdmNx.ParamEngine.Core.Evaluation;

namespace OdmNx.ParamEngine.Core.Expressions;

public interface IConditionEvaluator
{
    /// <summary>
    /// 对条件节点求值，返回 True / False / Unknown；缺失字段或无法转换的值都返回 Unknown。
    /// </summary>
    TruthValue Evaluate(ConditionNode node, ConditionContext context);

    /// <summary>
    /// 对值表达式求值，返回 Resolved / Missing / Failed 三态结果。
    /// </summary>
    EvaluationValue EvaluateValue(ValueExpression expression, ConditionContext context);
}

/// <summary>
/// Stateless reference evaluator for expression tree v1.
/// Missing fields and failed type conversions produce Unknown for conditions, or Missing/Failed for values.
/// </summary>
public sealed class ConditionEvaluator : IConditionEvaluator
{
    /// <summary>
    /// 按节点类型分派条件求值；逻辑节点短路，比较/成员/空值节点委托给对应私有方法。
    /// </summary>
    public TruthValue Evaluate(ConditionNode node, ConditionContext context)
    {
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(context);

        return node switch
        {
            AndNode and => ThreeValuedLogic.AndAll(and.Children.Select(child => Evaluate(child, context))),
            OrNode or => ThreeValuedLogic.OrAll(or.Children.Select(child => Evaluate(child, context))),
            NotNode not => ThreeValuedLogic.Not(Evaluate(not.Child, context)),
            ComparisonNode comparison => EvaluateComparison(comparison, context),
            InNode @in => EvaluateIn(@in, context),
            ExistsNode exists => EvaluateExists(exists, context),
            IsMissingNode isMissing => EvaluateIsMissing(isMissing, context),
            IsNullNode isNull => EvaluateIsNull(isNull, context),
            IsEmptyNode isEmpty => EvaluateIsEmpty(isEmpty, context),
            AnyNode any => EvaluateQuantifier(any, context, requireAll: false),
            AllNode all => EvaluateQuantifier(all, context, requireAll: true),
            BetweenNode between => EvaluateBetween(between, context),
            LetNode let => EvaluateLet(let, context),
            _ => throw new NotSupportedException($"Unsupported condition node type: {node.GetType().Name}")
        };
    }

    /// <summary>
    /// 按值表达式类型分派求值；字面量会被规范化为普通 CLR 值。
    /// </summary>
    public EvaluationValue EvaluateValue(ValueExpression expression, ConditionContext context)
    {
        ArgumentNullException.ThrowIfNull(expression);
        ArgumentNullException.ThrowIfNull(context);

        return expression switch
        {
            LiteralExpression literal => EvaluationValue.Ok(ValueCoercion.Normalize(literal.Value)),
            FieldExpression field => EvaluateField(field, context),
            VariableExpression variable => EvaluateVariable(variable, context),
            FunctionExpression function => EvaluateFunction(function, context),
            ArithmeticExpression arithmetic => EvaluateArithmetic(arithmetic, context),
            UnaryExpression unary => EvaluateUnary(unary, context),
            CountExpression count => EvaluateCount(count, context),
            IfExpression ifExpression => EvaluateIf(ifExpression, context),
            LetExpression letExpression => EvaluateLetExpression(letExpression, context),
            IndexExpression indexExpression => EvaluateIndex(indexExpression, context),
            ListExpression listExpression => EvaluateList(listExpression, context),
            MapExpression mapExpression => EvaluateMap(mapExpression, context),
            FilterExpression filterExpression => EvaluateFilter(filterExpression, context),
            SwitchExpression switchExpression => EvaluateSwitch(switchExpression, context),
            _ => EvaluationValue.Failed($"Unsupported value expression type: {expression.GetType().Name}")
        };
    }

    /// <summary>
    /// 从条件上下文读取字段；不存在时返回 Missing 而不是 null 或异常。
    /// </summary>
    private static EvaluationValue EvaluateField(FieldExpression expression, ConditionContext context)
        => context.TryGet(expression.Path, out var value)
            ? EvaluationValue.Ok(ValueCoercion.Normalize(value))
            : EvaluationValue.Missing($"Field '{expression.Path}' was not found.");

    /// <summary>
    /// 从量词局部变量作用域读取变量；不存在时返回 Missing。
    /// </summary>
    private static EvaluationValue EvaluateVariable(VariableExpression expression, ConditionContext context)
        => context.TryGetVariable(expression.Name, out var value)
            ? EvaluationValue.Ok(ValueCoercion.Normalize(value))
            : EvaluationValue.Missing($"Variable '{expression.Name}' was not found.");

    /// <summary>
    /// 分别求值比较节点左右两侧；任一侧未解析成功时整个比较返回 Unknown。
    /// </summary>
    private TruthValue EvaluateComparison(ComparisonNode node, ConditionContext context)
    {
        var left = EvaluateValue(node.Left, context);
        if (!left.IsResolved)
            return TruthValue.Unknown;

        var right = EvaluateValue(node.Right, context);
        if (!right.IsResolved)
            return TruthValue.Unknown;

        if (node.Tolerance is { } tolerance)
            return CompareWithTolerance(left.Value, node.Operator, right.Value, tolerance);

        return CompareValues(left.Value, node.Operator, right.Value, node.CaseSensitive);
    }

    /// <summary>
    /// 带容差的数值比较：仅支持 Equal/NotEqual，|left-right| &lt;= tolerance 视为相等；
    /// 容差为负、操作符不支持或操作数不可转为数值时返回 Unknown。
    /// </summary>
    private static TruthValue CompareWithTolerance(
        object? left,
        ComparisonOperator @operator,
        object? right,
        decimal tolerance)
    {
        if (tolerance < 0)
            return TruthValue.Unknown;

        if (@operator is not (ComparisonOperator.Equal or ComparisonOperator.NotEqual))
            return TruthValue.Unknown;

        if (!ValueCoercion.TryToDecimal(left, out var leftNumber) ||
            !ValueCoercion.TryToDecimal(right, out var rightNumber))
            return TruthValue.Unknown;

        try
        {
            var equal = decimal.Abs(leftNumber - rightNumber) <= tolerance;
            return (@operator == ComparisonOperator.Equal ? equal : !equal)
                ? TruthValue.True
                : TruthValue.False;
        }
        catch (OverflowException)
        {
            return TruthValue.Unknown;
        }
    }

    /// <summary>
    /// 判断实际值是否属于候选集合；候选中有无法解析的值时会保留 Unknown 的可能。
    /// </summary>
    private TruthValue EvaluateIn(InNode node, ConditionContext context)
    {
        var actual = EvaluateValue(node.Value, context);
        if (!actual.IsResolved)
            return TruthValue.Unknown;

        var sawUnknown = false;
        foreach (var candidateExpression in node.Values)
        {
            var candidate = EvaluateValue(candidateExpression, context);
            if (!candidate.IsResolved)
            {
                sawUnknown = true;
                continue;
            }

            if (ValueCoercion.ValuesEqual(actual.Value, candidate.Value))
                return TruthValue.True;
        }

        return sawUnknown ? TruthValue.Unknown : TruthValue.False;
    }

    /// <summary>
    /// 判断值是否“存在”：解析成功且不为 null。
    /// </summary>
    private TruthValue EvaluateExists(ExistsNode node, ConditionContext context)
    {
        var value = EvaluateValue(node.Value, context);
        return value.State switch
        {
            EvaluationValueState.Resolved => ValueCoercion.IsNullish(value.Value)
                ? TruthValue.False
                : TruthValue.True,
            EvaluationValueState.Missing => TruthValue.False,
            _ => TruthValue.Unknown
        };
    }

    /// <summary>
    /// 判断字段/变量是否缺失：仅 Missing 状态为 True，解析失败视为 Unknown。
    /// </summary>
    private TruthValue EvaluateIsMissing(IsMissingNode node, ConditionContext context)
    {
        var value = EvaluateValue(node.Value, context);
        return value.State switch
        {
            EvaluationValueState.Missing => TruthValue.True,
            EvaluationValueState.Resolved => TruthValue.False,
            _ => TruthValue.Unknown
        };
    }

    /// <summary>
    /// 判断字段是否“存在但值为 null”；字段缺失时返回 False，用于与 IsMissing 区分。
    /// </summary>
    private TruthValue EvaluateIsNull(IsNullNode node, ConditionContext context)
    {
        var value = EvaluateValue(node.Value, context);
        return value.State switch
        {
            EvaluationValueState.Resolved => ValueCoercion.IsNullish(value.Value)
                ? TruthValue.True
                : TruthValue.False,
            EvaluationValueState.Missing => TruthValue.False,
            _ => TruthValue.Unknown
        };
    }

    /// <summary>
    /// 判断解析后的值是否为空（null、空白字符串或空集合）；字段缺失时返回 False。
    /// </summary>
    private TruthValue EvaluateIsEmpty(IsEmptyNode node, ConditionContext context)
    {
        var value = EvaluateValue(node.Value, context);
        return value.State switch
        {
            EvaluationValueState.Resolved => ValueCoercion.IsEmptyValue(value.Value)
                ? TruthValue.True
                : TruthValue.False,
            EvaluationValueState.Missing => TruthValue.False,
            _ => TruthValue.Unknown
        };
    }

    /// <summary>
    /// 统一实现 Any/All 量词：逐项绑定变量并评估谓词，按三值逻辑处理 Unknown，并保留空集合语义。
    /// </summary>
    private TruthValue EvaluateQuantifier(
        ConditionNode node,
        ConditionContext context,
        bool requireAll)
    {
        var (collection, itemVariable, predicate) = node switch
        {
            AnyNode any => (any.Collection, any.ItemVariable, any.Predicate),
            AllNode all => (all.Collection, all.ItemVariable, all.Predicate),
            _ => throw new InvalidOperationException("Expected a quantifier node.")
        };

        var itemsValue = EvaluateValue(collection, context);
        if (!itemsValue.IsResolved)
            return TruthValue.Unknown;

        if (!ValueCoercion.TryEnumerateCollection(itemsValue.Value, out var items))
            return TruthValue.Unknown;

        if (items.Count == 0)
            return requireAll ? TruthValue.True : TruthValue.False;

        var sawUnknown = false;
        foreach (var item in items)
        {
            var itemContext = context.WithVariable(itemVariable, item);
            var truth = Evaluate(predicate, itemContext);

            if (requireAll)
            {
                if (truth == TruthValue.False)
                    return TruthValue.False;
            }
            else if (truth == TruthValue.True)
            {
                return TruthValue.True;
            }

            if (truth == TruthValue.Unknown)
                sawUnknown = true;
        }

        if (sawUnknown)
            return TruthValue.Unknown;

        return requireAll ? TruthValue.True : TruthValue.False;
    }

    /// <summary>
    /// 判断值是否落在下界与上界之间；边界是否包含由节点开关决定，任一操作数未解析返回 Unknown。
    /// </summary>
    private TruthValue EvaluateBetween(BetweenNode node, ConditionContext context)
    {
        var value = EvaluateValue(node.Value, context);
        if (!value.IsResolved)
            return TruthValue.Unknown;

        var lower = EvaluateValue(node.Lower, context);
        if (!lower.IsResolved)
            return TruthValue.Unknown;

        var upper = EvaluateValue(node.Upper, context);
        if (!upper.IsResolved)
            return TruthValue.Unknown;

        var lowerOperator = node.IncludeLower
            ? ComparisonOperator.GreaterThanOrEqual
            : ComparisonOperator.GreaterThan;
        var upperOperator = node.IncludeUpper
            ? ComparisonOperator.LessThanOrEqual
            : ComparisonOperator.LessThan;

        var lowerCheck = CompareValues(value.Value, lowerOperator, lower.Value);
        var upperCheck = CompareValues(value.Value, upperOperator, upper.Value);
        return ThreeValuedLogic.And(lowerCheck, upperCheck);
    }

    /// <summary>
    /// 求值条件层局部变量绑定：绑定值未解析时返回 Unknown，否则在扩展作用域内求值主体条件。
    /// </summary>
    private TruthValue EvaluateLet(LetNode node, ConditionContext context)
    {
        if (string.IsNullOrWhiteSpace(node.Name))
            return TruthValue.Unknown;

        var value = EvaluateValue(node.Value, context);
        if (!value.IsResolved)
            return TruthValue.Unknown;

        return Evaluate(node.Body, context.WithVariable(node.Name, value.Value));
    }

    /// <summary>
    /// 求值条件取值表达式：条件为 True/False 时求值对应分支，条件为 Unknown 时返回 Unknown 状态。
    /// </summary>
    private EvaluationValue EvaluateIf(IfExpression expression, ConditionContext context)
    {
        return Evaluate(expression.Condition, context) switch
        {
            TruthValue.True => EvaluateValue(expression.Then, context),
            TruthValue.False => EvaluateValue(expression.Else, context),
            _ => EvaluationValue.Unknown("If condition evaluated to Unknown.")
        };
    }

    /// <summary>
    /// 求值值层局部变量绑定：先求值绑定值并传播未解析状态，再在扩展作用域内求值主体表达式。
    /// </summary>
    private EvaluationValue EvaluateLetExpression(LetExpression expression, ConditionContext context)
    {
        if (string.IsNullOrWhiteSpace(expression.Name))
            return EvaluationValue.Failed("Let variable name must not be empty.");

        var value = EvaluateValue(expression.Value, context);
        if (!value.IsResolved)
            return value;

        return EvaluateValue(expression.Body, context.WithVariable(expression.Name, value.Value));
    }

    /// <summary>
    /// 求值索引/键访问：字典按字符串键（忽略大小写）查找，列表/数组/字符串按非负整数下标访问；
    /// 键或下标不存在返回 Missing，容器类型不支持或下标非法返回 Failed。
    /// </summary>
    private EvaluationValue EvaluateIndex(IndexExpression expression, ConditionContext context)
    {
        var collection = EvaluateValue(expression.Collection, context);
        if (!collection.IsResolved)
            return collection;

        var index = EvaluateValue(expression.Index, context);
        if (!index.IsResolved)
            return index;

        var container = collection.Value;

        if (ValueCoercion.TryGetDictionaryEntries(container, out _))
        {
            var key = ValueCoercion.ToInvariantString(index.Value);
            if (key is null)
                return EvaluationValue.Failed("Dictionary index key must not be null.");

            return ValueCoercion.TryGetByKey(container, key, out var value)
                ? EvaluationValue.Ok(ValueCoercion.Normalize(value))
                : EvaluationValue.Missing($"Key '{key}' was not found.");
        }

        if (container is string text)
        {
            if (!TryToInteger(index.Value, out var charIndex))
                return EvaluationValue.Failed("String index must be an integer.");

            return charIndex < 0 || charIndex >= text.Length
                ? EvaluationValue.Missing($"String index {charIndex} is out of range.")
                : EvaluationValue.Ok(text[charIndex].ToString());
        }

        if (ValueCoercion.TryEnumerateCollection(container, out var items))
        {
            if (!TryToInteger(index.Value, out var itemIndex))
                return EvaluationValue.Failed("Collection index must be an integer.");

            return itemIndex < 0 || itemIndex >= items.Count
                ? EvaluationValue.Missing($"Collection index {itemIndex} is out of range.")
                : EvaluationValue.Ok(items[itemIndex]);
        }

        return EvaluationValue.Failed("Index expression requires a dictionary, collection or string.");
    }

    /// <summary>
    /// 求值列表构造表达式：按顺序求值所有元素并返回新的列表；任一元素未解析时传播该结果。
    /// </summary>
    private EvaluationValue EvaluateList(ListExpression expression, ConditionContext context)
    {
        if (expression.Items is null)
            return EvaluationValue.Failed("List expression requires an items array.");

        var result = new List<object?>(expression.Items.Count);
        foreach (var item in expression.Items)
        {
            if (item is null)
                return EvaluationValue.Failed("List expression item must not be null.");

            var evaluated = EvaluateValue(item, context);
            if (!evaluated.IsResolved)
                return evaluated;

            result.Add(evaluated.Value);
        }

        return EvaluationValue.Ok(result);
    }

    /// <summary>
    /// 求值集合映射：逐项绑定变量并求值主体表达式，返回结果列表；任一元素未解析时传播该结果。
    /// </summary>
    private EvaluationValue EvaluateMap(MapExpression expression, ConditionContext context)
    {
        if (string.IsNullOrWhiteSpace(expression.ItemVariable))
            return EvaluationValue.Failed("Map expression requires a non-empty item variable.");

        var collection = EvaluateValue(expression.Collection, context);
        if (!collection.IsResolved)
            return collection;

        if (!ValueCoercion.TryEnumerateCollection(collection.Value, out var items))
            return EvaluationValue.Failed("Map expression requires a collection.");

        var result = new List<object?>(items.Count);
        foreach (var item in items)
        {
            var itemContext = context.WithVariable(expression.ItemVariable, item);
            var mapped = EvaluateValue(expression.Body, itemContext);
            if (!mapped.IsResolved)
                return mapped;

            result.Add(mapped.Value);
        }

        return EvaluationValue.Ok(result);
    }

    /// <summary>
    /// 求值集合过滤：逐项绑定变量并求值谓词，仅保留谓词为 True 的元素。
    /// </summary>
    private EvaluationValue EvaluateFilter(FilterExpression expression, ConditionContext context)
    {
        if (string.IsNullOrWhiteSpace(expression.ItemVariable))
            return EvaluationValue.Failed("Filter expression requires a non-empty item variable.");

        var collection = EvaluateValue(expression.Collection, context);
        if (!collection.IsResolved)
            return collection;

        if (!ValueCoercion.TryEnumerateCollection(collection.Value, out var items))
            return EvaluationValue.Failed("Filter expression requires a collection.");

        var result = new List<object?>();
        foreach (var item in items)
        {
            var itemContext = context.WithVariable(expression.ItemVariable, item);
            if (Evaluate(expression.Predicate, itemContext) == TruthValue.True)
                result.Add(item);
        }

        return EvaluationValue.Ok(result);
    }

    /// <summary>
    /// 求值 Switch 表达式：按顺序匹配第一个与判别值深度相等的 case；未匹配时使用默认分支；
    /// 若存在无法求值的 case 且尚未命中则返回 Unknown；无默认分支且无匹配返回 Failed。
    /// </summary>
    private EvaluationValue EvaluateSwitch(SwitchExpression expression, ConditionContext context)
    {
        var discriminant = EvaluateValue(expression.Discriminant, context);
        if (!discriminant.IsResolved)
            return discriminant;

        if (expression.Cases is null)
            return EvaluationValue.Failed("Switch expression requires a cases array.");

        var sawUnknownCase = false;
        foreach (var switchCase in expression.Cases)
        {
            if (switchCase is null)
                return EvaluationValue.Failed("Switch case must not be null.");

            var when = EvaluateValue(switchCase.When, context);
            if (!when.IsResolved)
            {
                sawUnknownCase = true;
                continue;
            }

            if (ValueCoercion.ValuesEqual(discriminant.Value, when.Value))
                return EvaluateValue(switchCase.Then, context);
        }

        if (sawUnknownCase)
            return EvaluationValue.Unknown("Switch case condition could not be resolved.");

        return expression.Default is not null
            ? EvaluateValue(expression.Default, context)
            : EvaluationValue.Failed("No switch expression case matched and no default was provided.");
    }

    /// <summary>
    /// 执行内置白名单函数；参数求值失败时传播失败状态，未知函数返回 Failed。
    /// 函数白名单与参数个数约束由 <see cref="BuiltinFunctions"/> 统一维护。
    /// </summary>
    private EvaluationValue EvaluateFunction(FunctionExpression expression, ConditionContext context)
    {
        var name = BuiltinFunctions.NormalizeName(expression.Name);

        if (name == "coalesce")
            return EvaluateCoalesce(expression.Arguments, context);

        var arguments = new List<EvaluationValue>(expression.Arguments.Count);
        foreach (var argument in expression.Arguments)
        {
            var evaluated = EvaluateValue(argument, context);
            if (!evaluated.IsResolved)
                return evaluated;
            arguments.Add(evaluated);
        }

        switch (name)
        {
            case "abs":
                if (arguments.Count != 1 || !ValueCoercion.TryToDecimal(arguments[0].Value, out var absValue))
                    return EvaluationValue.Failed("Function 'abs' requires one numeric argument.");
                return EvaluationValue.Ok(decimal.Abs(absValue));

            case "round":
                if (arguments.Count is < 1 or > 2 ||
                    !ValueCoercion.TryToDecimal(arguments[0].Value, out var roundValue))
                    return EvaluationValue.Failed("Function 'round' requires a number and optional digit count.");
                var digits = 0;
                var digitsDecimal = 0m;
                if (arguments.Count == 2)
                {
                    if (!ValueCoercion.TryToDecimal(arguments[1].Value, out digitsDecimal) ||
                        digitsDecimal != decimal.Truncate(digitsDecimal) ||
                        digitsDecimal is < 0 or > 28)
                        return EvaluationValue.Failed("Function 'round' digit count must be an integer between 0 and 28.");
                    digits = (int)digitsDecimal;
                }
                return EvaluationValue.Ok(decimal.Round(roundValue, digits, MidpointRounding.ToEven));

            case "trim":
            case "upper":
            case "lower":
                if (arguments.Count != 1)
                    return EvaluationValue.Failed($"Function '{name}' requires one argument.");
                var text = ValueCoercion.ToInvariantString(arguments[0].Value);
                if (text is null)
                    return EvaluationValue.Failed($"Function '{name}' requires a non-null string.");
                return EvaluationValue.Ok(name switch
                {
                    "trim" => text.Trim(),
                    "upper" => text.ToUpperInvariant(),
                    _ => text.ToLowerInvariant()
                });

            case "len":
            case "length":
                if (arguments.Count != 1)
                    return EvaluationValue.Failed($"Function '{name}' requires one argument.");
                if (arguments[0].Value is string stringValue)
                    return EvaluationValue.Ok(stringValue.Length);
                if (ValueCoercion.TryEnumerateCollection(arguments[0].Value, out var lengthItems))
                    return EvaluationValue.Ok(lengthItems.Count);
                return EvaluationValue.Failed($"Function '{name}' requires a string or collection.");

            case "count":
                if (arguments.Count != 1 ||
                    !ValueCoercion.TryEnumerateCollection(arguments[0].Value, out var countItems))
                    return EvaluationValue.Failed("Function 'count' requires one collection argument.");
                return EvaluationValue.Ok(countItems.Count);

            case "tostring":
                if (arguments.Count != 1)
                    return EvaluationValue.Failed("Function 'tostring' requires one argument.");
                return EvaluationValue.Ok(ValueCoercion.ToInvariantString(arguments[0].Value));

            case "todecimal":
                if (arguments.Count != 1 || !ValueCoercion.TryToDecimal(arguments[0].Value, out var decimalValue))
                    return EvaluationValue.Failed("Function 'todecimal' requires one numeric argument.");
                return EvaluationValue.Ok(decimalValue);

            case "toint":
                if (arguments.Count != 1 || !ValueCoercion.TryToDecimal(arguments[0].Value, out var intValue))
                    return EvaluationValue.Failed("Function 'toint' requires one numeric argument.");
                var truncated = decimal.Truncate(intValue);
                if (truncated < int.MinValue || truncated > int.MaxValue)
                    return EvaluationValue.Failed("Function 'toint' value is outside Int32 range.");
                return EvaluationValue.Ok((int)truncated);

            case "floor":
                if (arguments.Count != 1 || !ValueCoercion.TryToDecimal(arguments[0].Value, out var floorValue))
                    return EvaluationValue.Failed("Function 'floor' requires one numeric argument.");
                return EvaluationValue.Ok(decimal.Floor(floorValue));

            case "ceiling":
                if (arguments.Count != 1 || !ValueCoercion.TryToDecimal(arguments[0].Value, out var ceilingValue))
                    return EvaluationValue.Failed("Function 'ceiling' requires one numeric argument.");
                return EvaluationValue.Ok(decimal.Ceiling(ceilingValue));

            case "min":
            case "max":
            case "sum":
            case "avg":
                return EvaluateNumericAggregate(name, arguments);

            case "concat":
            {
                var builder = new System.Text.StringBuilder();
                foreach (var argument in arguments)
                    builder.Append(ValueCoercion.ToInvariantString(argument.Value) ?? string.Empty);
                return EvaluationValue.Ok(builder.ToString());
            }

            case "replace":
            {
                if (arguments.Count is < 3 or > 4)
                    return EvaluationValue.Failed("Function 'replace' requires text, oldValue, newValue and optional caseSensitive.");

                var sourceText = ValueCoercion.ToInvariantString(arguments[0].Value);
                var oldText = ValueCoercion.ToInvariantString(arguments[1].Value);
                var newText = ValueCoercion.ToInvariantString(arguments[2].Value);
                if (sourceText is null || oldText is null || newText is null)
                    return EvaluationValue.Failed("Function 'replace' requires non-null string arguments.");

                var caseSensitiveReplace = false;
                if (arguments.Count == 4 &&
                    !ValueCoercion.TryToBoolean(arguments[3].Value, out caseSensitiveReplace))
                    return EvaluationValue.Failed("Function 'replace' optional 4th argument must be boolean.");

                return EvaluationValue.Ok(sourceText.Replace(
                    oldText,
                    newText,
                    caseSensitiveReplace ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase));
            }

            case "todate":
            {
                if (arguments.Count is < 1 or > 2)
                    return EvaluationValue.Failed("Function 'todate' requires a date and optional exact format.");

                string? exactFormat = null;
                if (arguments.Count == 2)
                {
                    exactFormat = ValueCoercion.ToInvariantString(arguments[1].Value);
                    if (string.IsNullOrWhiteSpace(exactFormat))
                        return EvaluationValue.Failed("Function 'todate' format must not be empty.");
                }

                if (!ValueCoercion.TryToDateTime(arguments[0].Value, exactFormat, out var parsedDate))
                    return EvaluationValue.Failed("Function 'todate' requires one parseable date argument.");
                return EvaluationValue.Ok(parsedDate);
            }

            case "dateadd":
                return EvaluateDateAdd(arguments);

            case "datediff":
                return EvaluateDateDiff(arguments);

            case "datepart":
                return EvaluateDatePart(arguments);

            case "formatdate":
                return EvaluateFormatDate(arguments);

            case "distinct":
                return EvaluateDistinct(arguments);

            case "union":
                return EvaluateUnion(arguments);

            case "intersect":
                return EvaluateIntersect(arguments);

            case "first":
            case "last":
                return EvaluateFirstOrLast(name, arguments);

            case "join":
                return EvaluateJoin(arguments);

            case "split":
                return EvaluateSplit(arguments);

            case "substring":
                return EvaluateSubstring(arguments);

            case "regexextract":
                return EvaluateRegexExtract(arguments);

            default:
                return EvaluationValue.Failed($"Unknown function '{expression.Name}'.");
        }
    }

    /// <summary>
    /// 实现 coalesce：按顺序返回第一个解析成功且非 null 的参数；全部为 null 时返回 null。
    /// </summary>
    private EvaluationValue EvaluateCoalesce(
        IReadOnlyList<ValueExpression> arguments,
        ConditionContext context)
    {
        var sawResolved = false;
        foreach (var argument in arguments)
        {
            var evaluated = EvaluateValue(argument, context);
            if (!evaluated.IsResolved)
                continue;

            sawResolved = true;
            if (!ValueCoercion.IsNullish(evaluated.Value))
                return evaluated;
        }

        return sawResolved
            ? EvaluationValue.Ok(null)
            : EvaluationValue.Missing("No 'coalesce' argument could be resolved.");
    }

    /// <summary>
    /// 对数值做 min/max/sum/avg 聚合：单个参数为集合时聚合集合元素，否则聚合全部标量参数；
    /// 空集合、任何元素无法转为数值或溢出时返回 Failed。
    /// </summary>
    private static EvaluationValue EvaluateNumericAggregate(
        string name,
        IReadOnlyList<EvaluationValue> arguments)
    {
        IReadOnlyList<object?> values;
        if (arguments.Count == 1 &&
            ValueCoercion.TryEnumerateCollection(arguments[0].Value, out var items))
        {
            values = items;
        }
        else
        {
            values = arguments.Select(argument => argument.Value).ToList();
        }

        if (values.Count == 0)
            return EvaluationValue.Failed($"Function '{name}' requires at least one numeric value.");

        var numbers = new List<decimal>(values.Count);
        foreach (var value in values)
        {
            if (!ValueCoercion.TryToDecimal(value, out var number))
                return EvaluationValue.Failed($"Function '{name}' requires numeric values.");
            numbers.Add(number);
        }

        try
        {
            return name switch
            {
                "sum" => EvaluationValue.Ok(numbers.Sum()),
                "avg" => EvaluationValue.Ok(numbers.Average()),
                "min" => EvaluationValue.Ok(numbers.Min()),
                "max" => EvaluationValue.Ok(numbers.Max()),
                _ => EvaluationValue.Failed($"Unknown aggregate '{name}'.")
            };
        }
        catch (OverflowException ex)
        {
            return EvaluationValue.Failed($"Function '{name}' overflow: {ex.Message}");
        }
    }

    /// <summary>
    /// 实现 dateadd(date, amount, unit)：amount 必须为整数，unit 支持
    /// year(s)/month(s)/day(s)/hour(s)/minute(s)/second(s)；参数非法或日期越界返回 Failed。
    /// </summary>
    private static EvaluationValue EvaluateDateAdd(IReadOnlyList<EvaluationValue> arguments)
    {
        if (arguments.Count != 3 ||
            !ValueCoercion.TryToDateTime(arguments[0].Value, out var date) ||
            !TryToInteger(arguments[1].Value, out var amount))
            return EvaluationValue.Failed("Function 'dateadd' requires (date, integer amount, unit).");

        var unit = ValueCoercion.ToInvariantString(arguments[2].Value)?.Trim().ToLowerInvariant();
        try
        {
            return unit switch
            {
                "year" or "years" => EvaluationValue.Ok(date.AddYears(amount)),
                "month" or "months" => EvaluationValue.Ok(date.AddMonths(amount)),
                "day" or "days" => EvaluationValue.Ok(date.AddDays(amount)),
                "hour" or "hours" => EvaluationValue.Ok(date.AddHours(amount)),
                "minute" or "minutes" => EvaluationValue.Ok(date.AddMinutes(amount)),
                "second" or "seconds" => EvaluationValue.Ok(date.AddSeconds(amount)),
                _ => EvaluationValue.Failed("Function 'dateadd' unit must be years/months/days/hours/minutes/seconds.")
            };
        }
        catch (ArgumentOutOfRangeException)
        {
            return EvaluationValue.Failed("Function 'dateadd' result is outside the supported date range.");
        }
    }

    /// <summary>
    /// 实现 datediff(later, earlier, unit)：计算 later - earlier。
    /// day(s)/hour(s)/minute(s)/second(s) 返回精确小数差值；
    /// month(s)/year(s) 返回向零截断的完整日历月/年数（整数）。
    /// </summary>
    private static EvaluationValue EvaluateDateDiff(IReadOnlyList<EvaluationValue> arguments)
    {
        if (arguments.Count != 3 ||
            !ValueCoercion.TryToDateTime(arguments[0].Value, out var later) ||
            !ValueCoercion.TryToDateTime(arguments[1].Value, out var earlier))
            return EvaluationValue.Failed("Function 'datediff' requires (laterDate, earlierDate, unit).");

        var unit = ValueCoercion.ToInvariantString(arguments[2].Value)?.Trim().ToLowerInvariant();
        var ticks = (later - earlier).Ticks;

        return unit switch
        {
            "day" or "days" => EvaluationValue.Ok((decimal)ticks / TimeSpan.TicksPerDay),
            "hour" or "hours" => EvaluationValue.Ok((decimal)ticks / TimeSpan.TicksPerHour),
            "minute" or "minutes" => EvaluationValue.Ok((decimal)ticks / TimeSpan.TicksPerMinute),
            "second" or "seconds" => EvaluationValue.Ok((decimal)ticks / TimeSpan.TicksPerSecond),
            "month" or "months" => EvaluationValue.Ok(SignedFullMonths(earlier, later)),
            "year" or "years" => EvaluationValue.Ok(SignedFullYears(earlier, later)),
            _ => EvaluationValue.Failed("Function 'datediff' unit must be years/months/days/hours/minutes/seconds.")
        };
    }

    /// <summary>
    /// 实现 datepart(date, part)：返回 year/month/day/hour/minute/second/dayofweek（整数，Sunday=0）。
    /// </summary>
    private static EvaluationValue EvaluateDatePart(IReadOnlyList<EvaluationValue> arguments)
    {
        if (arguments.Count != 2 ||
            !ValueCoercion.TryToDateTime(arguments[0].Value, out var date))
            return EvaluationValue.Failed("Function 'datepart' requires (date, part).");

        var part = ValueCoercion.ToInvariantString(arguments[1].Value)?.Trim().ToLowerInvariant();
        return part switch
        {
            "year" => EvaluationValue.Ok(date.Year),
            "month" => EvaluationValue.Ok(date.Month),
            "day" => EvaluationValue.Ok(date.Day),
            "hour" => EvaluationValue.Ok(date.Hour),
            "minute" => EvaluationValue.Ok(date.Minute),
            "second" => EvaluationValue.Ok(date.Second),
            "dayofweek" => EvaluationValue.Ok((int)date.DayOfWeek),
            _ => EvaluationValue.Failed("Function 'datepart' part must be year/month/day/hour/minute/second/dayofweek.")
        };
    }

    /// <summary>
    /// 实现 formatdate(date, pattern)：使用 InvariantCulture 按 .NET 格式字符串格式化日期。
    /// </summary>
    private static EvaluationValue EvaluateFormatDate(IReadOnlyList<EvaluationValue> arguments)
    {
        if (arguments.Count != 2 ||
            !ValueCoercion.TryToDateTime(arguments[0].Value, out var date))
            return EvaluationValue.Failed("Function 'formatdate' requires (date, pattern).");

        var pattern = ValueCoercion.ToInvariantString(arguments[1].Value);
        if (string.IsNullOrEmpty(pattern))
            return EvaluationValue.Failed("Function 'formatdate' requires a non-empty pattern.");

        try
        {
            return EvaluationValue.Ok(date.ToString(pattern, System.Globalization.CultureInfo.InvariantCulture));
        }
        catch (FormatException)
        {
            return EvaluationValue.Failed("Function 'formatdate' received an invalid format pattern.");
        }
    }

    /// <summary>
    /// 实现 distinct(collection)：按出现顺序保留首次出现的元素，使用深度相等去重（忽略大小写）。
    /// </summary>
    private static EvaluationValue EvaluateDistinct(IReadOnlyList<EvaluationValue> arguments)
    {
        if (arguments.Count != 1 || !ValueCoercion.TryEnumerateCollection(arguments[0].Value, out var items))
            return EvaluationValue.Failed("Function 'distinct' requires one collection argument.");

        var result = new List<object?>();
        foreach (var item in items)
            AddIfDistinct(result, item);

        return EvaluationValue.Ok(result);
    }

    /// <summary>
    /// 实现 union(a, b)：返回两个集合去重后的并集，保持 a 在前、b 在后的首次出现顺序。
    /// </summary>
    private static EvaluationValue EvaluateUnion(IReadOnlyList<EvaluationValue> arguments)
    {
        if (arguments.Count != 2 ||
            !ValueCoercion.TryEnumerateCollection(arguments[0].Value, out var left) ||
            !ValueCoercion.TryEnumerateCollection(arguments[1].Value, out var right))
            return EvaluationValue.Failed("Function 'union' requires two collection arguments.");

        var result = new List<object?>();
        foreach (var item in left)
            AddIfDistinct(result, item);
        foreach (var item in right)
            AddIfDistinct(result, item);

        return EvaluationValue.Ok(result);
    }

    /// <summary>
    /// 实现 intersect(a, b)：返回同时存在于两个集合中的元素，去重并保持 a 中的出现顺序。
    /// </summary>
    private static EvaluationValue EvaluateIntersect(IReadOnlyList<EvaluationValue> arguments)
    {
        if (arguments.Count != 2 ||
            !ValueCoercion.TryEnumerateCollection(arguments[0].Value, out var left) ||
            !ValueCoercion.TryEnumerateCollection(arguments[1].Value, out var right))
            return EvaluationValue.Failed("Function 'intersect' requires two collection arguments.");

        var result = new List<object?>();
        foreach (var item in left)
        {
            if (!right.Any(candidate => ValueCoercion.ValuesEqual(item, candidate)))
                continue;

            AddIfDistinct(result, item);
        }

        return EvaluationValue.Ok(result);
    }

    /// <summary>
    /// 实现 first/last(collection)：返回首/尾元素；空集合返回 Missing。
    /// </summary>
    private static EvaluationValue EvaluateFirstOrLast(
        string name,
        IReadOnlyList<EvaluationValue> arguments)
    {
        if (arguments.Count != 1 || !ValueCoercion.TryEnumerateCollection(arguments[0].Value, out var items))
            return EvaluationValue.Failed($"Function '{name}' requires one collection argument.");

        if (items.Count == 0)
            return EvaluationValue.Missing($"Function '{name}' cannot read from an empty collection.");

        return EvaluationValue.Ok(name == "first" ? items[0] : items[^1]);
    }

    /// <summary>
    /// 实现 join(collection, separator)：把集合元素转为 invariant 字符串并用分隔符拼接（null 元素按空串处理）。
    /// </summary>
    private static EvaluationValue EvaluateJoin(IReadOnlyList<EvaluationValue> arguments)
    {
        if (arguments.Count != 2 || !ValueCoercion.TryEnumerateCollection(arguments[0].Value, out var items))
            return EvaluationValue.Failed("Function 'join' requires (collection, separator).");

        var separator = ValueCoercion.ToInvariantString(arguments[1].Value);
        if (separator is null)
            return EvaluationValue.Failed("Function 'join' separator must not be null.");

        var parts = items.Select(item => ValueCoercion.ToInvariantString(item) ?? string.Empty);
        return EvaluationValue.Ok(string.Join(separator, parts));
    }

    /// <summary>
    /// 实现 split(text, separator)：按非空分隔符拆分字符串并返回字符串列表。
    /// </summary>
    private static EvaluationValue EvaluateSplit(IReadOnlyList<EvaluationValue> arguments)
    {
        if (arguments.Count != 2)
            return EvaluationValue.Failed("Function 'split' requires (text, separator).");

        var text = ValueCoercion.ToInvariantString(arguments[0].Value);
        var separator = ValueCoercion.ToInvariantString(arguments[1].Value);
        if (text is null || string.IsNullOrEmpty(separator))
            return EvaluationValue.Failed("Function 'split' requires non-null text and non-empty separator.");

        var parts = text.Split(new[] { separator }, StringSplitOptions.None)
            .Cast<object?>()
            .ToList();
        return EvaluationValue.Ok(parts);
    }

    /// <summary>
    /// 实现 substring(text, start, length?)：按 0 起始下标截取子串；越界或负数参数返回 Failed。
    /// </summary>
    private static EvaluationValue EvaluateSubstring(IReadOnlyList<EvaluationValue> arguments)
    {
        if (arguments.Count is < 2 or > 3)
            return EvaluationValue.Failed("Function 'substring' requires (text, startIndex[, length]).");

        var text = ValueCoercion.ToInvariantString(arguments[0].Value);
        if (text is null || !TryToInteger(arguments[1].Value, out var start))
            return EvaluationValue.Failed("Function 'substring' requires text and integer start index.");

        var length = text.Length - start;
        if (arguments.Count == 3 && !TryToInteger(arguments[2].Value, out length))
            return EvaluationValue.Failed("Function 'substring' length must be an integer.");

        if (start < 0 || length < 0 || (long)start + length > text.Length)
            return EvaluationValue.Failed("Function 'substring' range is outside the string.");

        return EvaluationValue.Ok(text.Substring(start, length));
    }

    /// <summary>
    /// 实现 regexextract(text, pattern, group=0, caseSensitive=false)：返回第一个匹配的指定分组；
    /// 无匹配返回 null；非法表达式、超时或分组越界返回 Failed。
    /// </summary>
    private static EvaluationValue EvaluateRegexExtract(IReadOnlyList<EvaluationValue> arguments)
    {
        if (arguments.Count is < 2 or > 4)
            return EvaluationValue.Failed("Function 'regexextract' requires (text, pattern[, group, caseSensitive]).");

        var text = ValueCoercion.ToInvariantString(arguments[0].Value);
        var pattern = ValueCoercion.ToInvariantString(arguments[1].Value);
        if (text is null || pattern is null)
            return EvaluationValue.Failed("Function 'regexextract' requires non-null text and pattern.");

        var group = 0;
        if (arguments.Count >= 3 && !TryToInteger(arguments[2].Value, out group))
            return EvaluationValue.Failed("Function 'regexextract' group must be an integer.");

        var caseSensitive = false;
        if (arguments.Count == 4 && !ValueCoercion.TryToBoolean(arguments[3].Value, out caseSensitive))
            return EvaluationValue.Failed("Function 'regexextract' caseSensitive must be boolean.");

        if (group < 0)
            return EvaluationValue.Failed("Function 'regexextract' group must be >= 0.");

        try
        {
            var options = RegexOptions.CultureInvariant |
                (caseSensitive ? RegexOptions.None : RegexOptions.IgnoreCase);
            var match = Regex.Match(text, pattern, options, TimeSpan.FromMilliseconds(100));
            if (!match.Success)
                return EvaluationValue.Ok(null);

            if (group >= match.Groups.Count)
                return EvaluationValue.Failed($"Function 'regexextract' group {group} does not exist.");

            return EvaluationValue.Ok(match.Groups[group].Value);
        }
        catch (ArgumentException)
        {
            return EvaluationValue.Failed("Function 'regexextract' received an invalid pattern.");
        }
        catch (RegexMatchTimeoutException)
        {
            return EvaluationValue.Failed("Function 'regexextract' timed out.");
        }
    }

    /// <summary>
    /// 若列表中尚不存在与 <paramref name="item"/> 深度相等的元素，则追加到列表。
    /// </summary>
    private static void AddIfDistinct(List<object?> result, object? item)
    {
        if (!result.Any(existing => ValueCoercion.ValuesEqual(existing, item)))
            result.Add(item);
    }

    /// <summary>
    /// 把值转换为整数；只接受没有小数部分的数值（如 3、3.0、"3"），其余返回 false。
    /// </summary>
    private static bool TryToInteger(object? value, out int result)
    {
        result = 0;
        if (!ValueCoercion.TryToDecimal(value, out var number) ||
            number != decimal.Truncate(number) ||
            number < int.MinValue ||
            number > int.MaxValue)
            return false;

        result = (int)number;
        return true;
    }

    /// <summary>
    /// 计算两个日期之间的完整日历月数（忽略不足一个月的余量），顺序无关。
    /// </summary>
    private static int FullMonthsBetween(DateTime start, DateTime end)
    {
        var months = (end.Year - start.Year) * 12 + (end.Month - start.Month);
        if (end.Day < start.Day ||
            (end.Day == start.Day && end.TimeOfDay < start.TimeOfDay))
            months--;
        return Math.Max(0, months);
    }

    /// <summary>
    /// 计算两个日期之间的完整日历年数（忽略不足一年的余量），顺序无关。
    /// </summary>
    private static int FullYearsBetween(DateTime start, DateTime end)
    {
        var years = end.Year - start.Year;
        if (end.Month < start.Month ||
            (end.Month == start.Month &&
             (end.Day < start.Day ||
              (end.Day == start.Day && end.TimeOfDay < start.TimeOfDay))))
            years--;
        return Math.Max(0, years);
    }

    /// <summary>
    /// 计算带符号的完整日历月差：later 早于 earlier 时返回负数。
    /// </summary>
    private static int SignedFullMonths(DateTime earlier, DateTime later)
        => later >= earlier
            ? FullMonthsBetween(earlier, later)
            : -FullMonthsBetween(later, earlier);

    /// <summary>
    /// 计算带符号的完整日历年份差：later 早于 earlier 时返回负数。
    /// </summary>
    private static int SignedFullYears(DateTime earlier, DateTime later)
        => later >= earlier
            ? FullYearsBetween(earlier, later)
            : -FullYearsBetween(later, earlier);

    /// <summary>
    /// 对数值执行二元算术；除零、类型不符或溢出时返回 Failed，不向调用方抛异常。
    /// </summary>
    private EvaluationValue EvaluateArithmetic(ArithmeticExpression expression, ConditionContext context)
    {
        var left = EvaluateValue(expression.Left, context);
        if (!left.IsResolved)
            return left;

        var right = EvaluateValue(expression.Right, context);
        if (!right.IsResolved)
            return right;

        if (!ValueCoercion.TryToDecimal(left.Value, out var leftNumber) ||
            !ValueCoercion.TryToDecimal(right.Value, out var rightNumber))
            return EvaluationValue.Failed("Arithmetic requires numeric operands.");

        try
        {
            return expression.Operator switch
            {
                ArithmeticOperator.Add => EvaluationValue.Ok(leftNumber + rightNumber),
                ArithmeticOperator.Subtract => EvaluationValue.Ok(leftNumber - rightNumber),
                ArithmeticOperator.Multiply => EvaluationValue.Ok(leftNumber * rightNumber),
                ArithmeticOperator.Divide when rightNumber == 0 =>
                    EvaluationValue.Failed("Division by zero."),
                ArithmeticOperator.Divide => EvaluationValue.Ok(leftNumber / rightNumber),
                ArithmeticOperator.Modulo when rightNumber == 0 =>
                    EvaluationValue.Failed("Modulo by zero."),
                ArithmeticOperator.Modulo => EvaluationValue.Ok(leftNumber % rightNumber),
                _ => EvaluationValue.Failed("Unsupported arithmetic operator.")
            };
        }
        catch (OverflowException ex)
        {
            return EvaluationValue.Failed($"Arithmetic overflow: {ex.Message}");
        }
    }

    /// <summary>
    /// 执行一元运算；v1 仅支持数值取负（Negate）。
    /// </summary>
    private EvaluationValue EvaluateUnary(UnaryExpression expression, ConditionContext context)
    {
        var operand = EvaluateValue(expression.Operand, context);
        if (!operand.IsResolved)
            return operand;

        if (!ValueCoercion.TryToDecimal(operand.Value, out var number))
            return EvaluationValue.Failed("Unary operator requires a numeric operand.");

        return expression.Operator switch
        {
            UnaryOperator.Negate => EvaluationValue.Ok(-number),
            _ => EvaluationValue.Failed("Unsupported unary operator.")
        };
    }

    /// <summary>
    /// 统计集合元素数量；带谓词时只统计谓词为 True 的元素（Unknown 不计入）。
    /// </summary>
    private EvaluationValue EvaluateCount(CountExpression expression, ConditionContext context)
    {
        var collection = EvaluateValue(expression.Collection, context);
        if (!collection.IsResolved)
            return collection;

        if (!ValueCoercion.TryEnumerateCollection(collection.Value, out var items))
            return EvaluationValue.Failed("Function 'count' requires a collection.");

        if (expression.Predicate is null)
            return EvaluationValue.Ok(items.Count);

        var count = 0;
        foreach (var item in items)
        {
            var itemContext = context.WithVariable(expression.ItemVariable, item);
            if (Evaluate(expression.Predicate, itemContext) == TruthValue.True)
                count++;
        }

        return EvaluationValue.Ok(count);
    }

    /// <summary>
    /// 按统一规则比较两个已解析值：null → 等值/大小 → 字符串/集合操作 → 数值 → 日期 → 字符串。
    /// <paramref name="caseSensitive"/> 控制字符串相等与字符串操作符是否区分大小写。
    /// </summary>
    private static TruthValue CompareValues(
        object? left,
        ComparisonOperator @operator,
        object? right,
        bool caseSensitive = false)
    {
        if (ValueCoercion.IsNullish(left) || ValueCoercion.IsNullish(right))
        {
            var bothNull = ValueCoercion.IsNullish(left) && ValueCoercion.IsNullish(right);
            return @operator switch
            {
                ComparisonOperator.Equal => bothNull ? TruthValue.True : TruthValue.False,
                ComparisonOperator.NotEqual => bothNull ? TruthValue.False : TruthValue.True,
                _ => TruthValue.Unknown
            };
        }

        switch (@operator)
        {
            case ComparisonOperator.Equal:
                return ValueCoercion.ValuesEqual(left, right, ignoreCase: !caseSensitive)
                    ? TruthValue.True
                    : TruthValue.False;
            case ComparisonOperator.NotEqual:
                return ValueCoercion.ValuesEqual(left, right, ignoreCase: !caseSensitive)
                    ? TruthValue.False
                    : TruthValue.True;
            case ComparisonOperator.Contains:
            case ComparisonOperator.StartsWith:
            case ComparisonOperator.EndsWith:
            case ComparisonOperator.Regex:
                return EvaluateStringOperator(@operator, left, right, caseSensitive);
        }

        if (ValueCoercion.TryToDecimal(left, out var leftNumber) &&
            ValueCoercion.TryToDecimal(right, out var rightNumber))
        {
            return Compare(leftNumber.CompareTo(rightNumber), @operator);
        }

        if (ValueCoercion.TryToDateTime(left, out var leftDate) &&
            ValueCoercion.TryToDateTime(right, out var rightDate))
        {
            return Compare(leftDate.CompareTo(rightDate), @operator);
        }

        var leftText = ValueCoercion.ToInvariantString(left);
        var rightText = ValueCoercion.ToInvariantString(right);
        if (leftText is null || rightText is null)
            return TruthValue.Unknown;

        return Compare(string.Compare(leftText, rightText, StringComparison.OrdinalIgnoreCase),
            @operator);
    }

    /// <summary>
    /// 执行字符串/集合操作符：
    /// - Contains：左侧字典按键判断、左侧集合按元素深度相等判断，否则按字符串子串判断；
    /// - StartsWith/EndsWith/Regex：仅接受标量字符串，集合/字典操作数返回 Unknown；
    /// - Regex 带 100ms 超时并把非法表达式/超时视为 Unknown；
    /// - <paramref name="caseSensitive"/> 控制是否忽略大小写。
    /// </summary>
    private static TruthValue EvaluateStringOperator(
        ComparisonOperator @operator,
        object? leftValue,
        object? rightValue,
        bool caseSensitive)
    {
        if (@operator == ComparisonOperator.Contains)
        {
            if (ValueCoercion.TryGetDictionaryEntries(leftValue, out var dictionaryEntries))
            {
                var key = ValueCoercion.ToInvariantString(rightValue);
                if (key is null)
                    return TruthValue.Unknown;

                var containsKey = dictionaryEntries.Any(pair =>
                    string.Equals(pair.Key, key, StringComparison.OrdinalIgnoreCase));
                return containsKey ? TruthValue.True : TruthValue.False;
            }

            if (ValueCoercion.TryEnumerateCollection(leftValue, out var collectionItems))
            {
                var containsItem = collectionItems.Any(item =>
                    ValueCoercion.ValuesEqual(item, rightValue, ignoreCase: !caseSensitive));
                return containsItem ? TruthValue.True : TruthValue.False;
            }
        }
        else if (IsCompositeValue(leftValue) || IsCompositeValue(rightValue))
        {
            return TruthValue.Unknown;
        }

        var left = ValueCoercion.ToInvariantString(leftValue);
        var right = ValueCoercion.ToInvariantString(rightValue);
        if (left is null || right is null)
            return TruthValue.Unknown;

        var comparison = caseSensitive ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;

        if (@operator == ComparisonOperator.Regex)
        {
            try
            {
                var options = RegexOptions.CultureInvariant |
                    (caseSensitive ? RegexOptions.None : RegexOptions.IgnoreCase);
                var matched = Regex.IsMatch(
                    left,
                    right,
                    options,
                    TimeSpan.FromMilliseconds(100));
                return matched ? TruthValue.True : TruthValue.False;
            }
            catch (ArgumentException)
            {
                return TruthValue.Unknown;
            }
            catch (RegexMatchTimeoutException)
            {
                return TruthValue.Unknown;
            }
        }

        var stringMatched = @operator switch
        {
            ComparisonOperator.Contains => left.Contains(right, comparison),
            ComparisonOperator.StartsWith => left.StartsWith(right, comparison),
            ComparisonOperator.EndsWith => left.EndsWith(right, comparison),
            _ => false
        };

        return stringMatched ? TruthValue.True : TruthValue.False;
    }

    /// <summary>
    /// 判断值是否为集合或字典（字符串和标量不算复合值），用于拒绝不适用的字符串操作符。
    /// </summary>
    private static bool IsCompositeValue(object? value)
    {
        if (ValueCoercion.IsNullish(value) || value is string)
            return false;

        return ValueCoercion.TryGetDictionaryEntries(value, out _) ||
               ValueCoercion.TryEnumerateCollection(value, out _);
    }

    /// <summary>
    /// 根据整数比较结果映射到大小比较操作符的 True/False 结果。
    /// </summary>
    private static TruthValue Compare(int comparison, ComparisonOperator @operator)
    {
        var matched = @operator switch
        {
            ComparisonOperator.GreaterThan => comparison > 0,
            ComparisonOperator.GreaterThanOrEqual => comparison >= 0,
            ComparisonOperator.LessThan => comparison < 0,
            ComparisonOperator.LessThanOrEqual => comparison <= 0,
            ComparisonOperator.Equal => comparison == 0,
            ComparisonOperator.NotEqual => comparison != 0,
            _ => false
        };

        return matched ? TruthValue.True : TruthValue.False;
    }
}
