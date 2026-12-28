using OdmNx.ParamEngine.Core.Evaluation;
using OdmNx.ParamEngine.Core.Expressions;

namespace OdmNx.Host.Application.Orchestration;

/// <summary>从 Core 条件/值表达式中提取字段路径引用（含 filter/map/any 里的 item 变量映射）。</summary>
internal static class ConditionFieldPathExtractor
{
    /// <summary>提取规则集内所有条件与动作值引用的字段路径及动作目标参数。</summary>
    public static RuleSetFieldUsage Extract(RuleSetSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var conditionPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var actionValuePaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var assignedTargets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var rule in snapshot.Rules)
        {
            VisitCondition(rule.Condition, EmptyBindings, conditionPaths);
            foreach (var action in rule.Actions)
            {
                if (!string.IsNullOrWhiteSpace(action.TargetParameter))
                    assignedTargets.Add(action.TargetParameter.Trim());
                VisitValue(action.Value, EmptyBindings, actionValuePaths);
            }
        }

        return new RuleSetFieldUsage(
            conditionPaths.OrderBy(path => path, StringComparer.OrdinalIgnoreCase).ToArray(),
            actionValuePaths.OrderBy(path => path, StringComparer.OrdinalIgnoreCase).ToArray(),
            assignedTargets.OrderBy(path => path, StringComparer.OrdinalIgnoreCase).ToArray());
    }

    /// <summary>提取单个条件节点引用的字段路径。</summary>
    public static IReadOnlyList<string> ExtractConditionPaths(ConditionNode condition)
    {
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        VisitCondition(condition, EmptyBindings, paths);
        return paths.OrderBy(path => path, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    private static readonly IReadOnlyDictionary<string, string> EmptyBindings =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    private static void VisitCondition(
        ConditionNode? node,
        IReadOnlyDictionary<string, string> bindings,
        ISet<string> paths)
    {
        switch (node)
        {
            case null:
                return;
            case AndNode and:
                foreach (var child in and.Children)
                    VisitCondition(child, bindings, paths);
                return;
            case OrNode or:
                foreach (var child in or.Children)
                    VisitCondition(child, bindings, paths);
                return;
            case NotNode not:
                VisitCondition(not.Child, bindings, paths);
                return;
            case ComparisonNode comparison:
                VisitValue(comparison.Left, bindings, paths);
                VisitValue(comparison.Right, bindings, paths);
                return;
            case InNode @in:
                VisitValue(@in.Value, bindings, paths);
                foreach (var value in @in.Values)
                    VisitValue(value, bindings, paths);
                return;
            case ExistsNode exists:
                VisitValue(exists.Value, bindings, paths);
                return;
            case IsMissingNode isMissing:
                VisitValue(isMissing.Value, bindings, paths);
                return;
            case IsNullNode isNull:
                VisitValue(isNull.Value, bindings, paths);
                return;
            case IsEmptyNode isEmpty:
                VisitValue(isEmpty.Value, bindings, paths);
                return;
            case AnyNode any:
                VisitValue(any.Collection, bindings, paths);
                VisitCondition(any.Predicate, BindItem(bindings, any.ItemVariable, any.Collection), paths);
                return;
            case AllNode all:
                VisitValue(all.Collection, bindings, paths);
                VisitCondition(all.Predicate, BindItem(bindings, all.ItemVariable, all.Collection), paths);
                return;
            case BetweenNode between:
                VisitValue(between.Value, bindings, paths);
                VisitValue(between.Lower, bindings, paths);
                VisitValue(between.Upper, bindings, paths);
                return;
            case LetNode let:
                VisitValue(let.Value, bindings, paths);
                VisitCondition(let.Body, BindVariable(bindings, let.Name, let.Value), paths);
                return;
        }
    }

    private static void VisitValue(
        ValueExpression? expression,
        IReadOnlyDictionary<string, string> bindings,
        ISet<string> paths)
    {
        switch (expression)
        {
            case null:
            case LiteralExpression:
            case VariableExpression:
                return;
            case FieldExpression field:
                var resolved = ResolvePath(field.Path, bindings);
                if (!string.IsNullOrWhiteSpace(resolved))
                    paths.Add(resolved);
                return;
            case FunctionExpression function:
                foreach (var argument in function.Arguments)
                    VisitValue(argument, bindings, paths);
                return;
            case ArithmeticExpression arithmetic:
                VisitValue(arithmetic.Left, bindings, paths);
                VisitValue(arithmetic.Right, bindings, paths);
                return;
            case UnaryExpression unary:
                VisitValue(unary.Operand, bindings, paths);
                return;
            case CountExpression count:
                VisitValue(count.Collection, bindings, paths);
                if (count.Predicate is not null)
                    VisitCondition(count.Predicate, BindItem(bindings, count.ItemVariable, count.Collection), paths);
                return;
            case IfExpression ifExpression:
                VisitCondition(ifExpression.Condition, bindings, paths);
                VisitValue(ifExpression.Then, bindings, paths);
                VisitValue(ifExpression.Else, bindings, paths);
                return;
            case LetExpression let:
                VisitValue(let.Value, bindings, paths);
                VisitValue(let.Body, BindVariable(bindings, let.Name, let.Value), paths);
                return;
            case IndexExpression index:
                VisitValue(index.Collection, bindings, paths);
                VisitValue(index.Index, bindings, paths);
                return;
            case ListExpression list:
                foreach (var item in list.Items)
                    VisitValue(item, bindings, paths);
                return;
            case MapExpression map:
                VisitValue(map.Collection, bindings, paths);
                VisitValue(map.Body, BindItem(bindings, map.ItemVariable, map.Collection), paths);
                return;
            case FilterExpression filter:
                VisitValue(filter.Collection, bindings, paths);
                VisitCondition(filter.Predicate, BindItem(bindings, filter.ItemVariable, filter.Collection), paths);
                return;
            case SwitchExpression @switch:
                VisitValue(@switch.Discriminant, bindings, paths);
                foreach (var switchCase in @switch.Cases)
                {
                    VisitValue(switchCase.When, bindings, paths);
                    VisitValue(switchCase.Then, bindings, paths);
                }

                VisitValue(@switch.Default, bindings, paths);
                return;
        }
    }

    private static IReadOnlyDictionary<string, string> BindItem(
        IReadOnlyDictionary<string, string> bindings,
        string itemVariable,
        ValueExpression collection)
    {
        var collectionPath = TryResolvePath(collection, bindings);
        return BindVariable(bindings, itemVariable, collectionPath);
    }

    private static IReadOnlyDictionary<string, string> BindVariable(
        IReadOnlyDictionary<string, string> bindings,
        string variableName,
        ValueExpression value)
        => BindVariable(bindings, variableName, TryResolvePath(value, bindings));

    private static IReadOnlyDictionary<string, string> BindVariable(
        IReadOnlyDictionary<string, string> bindings,
        string variableName,
        string? resolvedPath)
    {
        if (string.IsNullOrWhiteSpace(variableName) || string.IsNullOrWhiteSpace(resolvedPath))
            return bindings;

        var copy = new Dictionary<string, string>(bindings, StringComparer.OrdinalIgnoreCase)
        {
            [variableName] = resolvedPath
        };
        return copy;
    }

    private static string? TryResolvePath(
        ValueExpression? expression,
        IReadOnlyDictionary<string, string> bindings)
    {
        return expression switch
        {
            FieldExpression field => ResolvePath(field.Path, bindings),
            IndexExpression index => TryResolvePath(index.Collection, bindings),
            _ => null
        };
    }

    private static string ResolvePath(
        string? path,
        IReadOnlyDictionary<string, string> bindings)
    {
        if (string.IsNullOrWhiteSpace(path))
            return string.Empty;

        var trimmed = path.Trim();
        var dotIndex = trimmed.IndexOf('.');
        if (dotIndex <= 0)
        {
            return bindings.TryGetValue(trimmed, out var boundWhole)
                ? boundWhole
                : trimmed;
        }

        var prefix = trimmed[..dotIndex];
        if (!bindings.TryGetValue(prefix, out var boundPrefix))
            return trimmed;

        return boundPrefix + trimmed[dotIndex..];
    }
}

/// <summary>规则集字段提取结果。</summary>
internal sealed record RuleSetFieldUsage(
    IReadOnlyList<string> ConditionPaths,
    IReadOnlyList<string> ActionValuePaths,
    IReadOnlyList<string> AssignedTargets);
