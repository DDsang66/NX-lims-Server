using System.Collections;
using System.Text.Json;

namespace OdmNx.ParamEngine.Core.Evaluation;

/// <summary>
/// Read-only condition lookup. Hosts pass their condition dictionary through this adapter
/// so the core does not need to know NX-lims ConditionPool or EF entities.
/// </summary>
public sealed class ConditionContext
{
    private readonly IReadOnlyDictionary<string, object?> _values;
    private readonly IReadOnlyDictionary<string, object?>? _variables;
    private readonly IReadOnlyDictionary<string, object?>? _extraValues;

    /// <summary>
    /// 使用宿主的条件字典创建只读上下文；不复制字典内容，调用方应在计算期间保持其不可变。
    /// </summary>
    public ConditionContext(IReadOnlyDictionary<string, object?> values)
        : this(values ?? throw new ArgumentNullException(nameof(values)), null, null)
    {
    }

    /// <summary>
    /// 初始化条件值字典、量词局部变量作用域与动作链追加字段覆盖层。
    /// </summary>
    private ConditionContext(
        IReadOnlyDictionary<string, object?> values,
        IReadOnlyDictionary<string, object?>? variables,
        IReadOnlyDictionary<string, object?>? extraValues)
    {
        _values = values;
        _variables = variables;
        _extraValues = extraValues;
    }

    public static ConditionContext Empty { get; } =
        new(new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase));

    /// <summary>
    /// 复制当前变量作用域并绑定一个量词变量（如 Any/All/Count 的 item），返回新的上下文，不修改原对象。
    /// </summary>
    public ConditionContext WithVariable(string name, object? value)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Variable name must not be empty.", nameof(name));

        var variables = _variables is null
            ? new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
            : new Dictionary<string, object?>(_variables, StringComparer.OrdinalIgnoreCase);

        variables[name] = value;
        return new ConditionContext(_values, variables, _extraValues);
    }

    /// <summary>
    /// 复制当前上下文并追加/覆盖一个字段值，返回新的上下文且不修改原对象；
    /// 主要用于同一规则内多个赋值动作按顺序互相引用已生成参数。
    /// 查找优先级：量词/let 变量 → 追加字段 → 原始条件字段。
    /// </summary>
    public ConditionContext WithValue(string fieldPath, object? value)
    {
        if (string.IsNullOrWhiteSpace(fieldPath))
            throw new ArgumentException("Field path must not be empty.", nameof(fieldPath));

        var extraValues = _extraValues is null
            ? new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
            : new Dictionary<string, object?>(_extraValues, StringComparer.OrdinalIgnoreCase);

        extraValues[fieldPath] = value;
        return new ConditionContext(_values, _variables, extraValues);
    }

    /// <summary>
    /// 在量词局部变量作用域中按名称读取变量，名称匹配忽略大小写。
    /// </summary>
    public bool TryGetVariable(string name, out object? value)
    {
        if (_variables is not null && TryGetKey(_variables, name, out value))
            return true;

        value = null;
        return false;
    }

    /// <summary>
    /// 按字段路径读取值：优先查量词变量，再查条件字典；支持点号访问嵌套对象且忽略大小写。
    /// </summary>
    public bool TryGet(string fieldPath, out object? value)
    {
        if (string.IsNullOrWhiteSpace(fieldPath))
        {
            value = null;
            return false;
        }

        if (_variables is not null && TryGetFromRoot(_variables, fieldPath, out value))
            return true;

        if (_extraValues is not null && TryGetFromRoot(_extraValues, fieldPath, out value))
            return true;

        if (TryGetFromRoot(_values, fieldPath, out value))
            return true;

        value = null;
        return false;
    }

    /// <summary>
    /// 从字典根节点解析路径：先尝试完整键，再按第一个点号拆分为根字段与剩余嵌套路径。
    /// </summary>
    private static bool TryGetFromRoot(
        IReadOnlyDictionary<string, object?> root,
        string path,
        out object? value)
    {
        if (TryGetKey(root, path, out value))
            return true;

        var firstDot = path.IndexOf('.');
        if (firstDot <= 0)
        {
            value = null;
            return false;
        }

        if (!TryGetKey(root, path[..firstDot], out var current))
        {
            value = null;
            return false;
        }

        return TryGetNested(current, path[(firstDot + 1)..], out value);
    }

    /// <summary>
    /// 按点号逐段访问嵌套对象，任意一段缺失时返回 false。
    /// </summary>
    private static bool TryGetNested(object? current, string path, out object? value)
    {
        foreach (var segment in path.Split('.', StringSplitOptions.RemoveEmptyEntries))
        {
            if (!TryGetSegment(current, segment, out current))
            {
                value = null;
                return false;
            }
        }

        value = current;
        return true;
    }

    /// <summary>
    /// 从字典中按键读取，先精确匹配，失败后再做大小写不敏感匹配。
    /// </summary>
    private static bool TryGetKey(
        IReadOnlyDictionary<string, object?> dictionary,
        string key,
        out object? value)
    {
        if (dictionary.TryGetValue(key, out value))
            return true;

        foreach (var pair in dictionary)
        {
            if (string.Equals(pair.Key, key, StringComparison.OrdinalIgnoreCase))
            {
                value = pair.Value;
                return true;
            }
        }

        value = null;
        return false;
    }

    /// <summary>
    /// 读取嵌套对象的一段：支持 JsonElement 对象、只读字典和普通字典。
    /// </summary>
    private static bool TryGetSegment(object? current, string segment, out object? value)
    {
        switch (current)
        {
            case null:
                value = null;
                return false;

            case JsonElement element when element.ValueKind == JsonValueKind.Object:
                foreach (var property in element.EnumerateObject())
                {
                    if (string.Equals(property.Name, segment, StringComparison.OrdinalIgnoreCase))
                    {
                        value = ValueCoercion.Normalize(property.Value);
                        return true;
                    }
                }

                value = null;
                return false;

            case IReadOnlyDictionary<string, object?> readOnlyDictionary:
                return TryGetKey(readOnlyDictionary, segment, out value);

            case IDictionary<string, object?> dictionary:
                if (dictionary.TryGetValue(segment, out value))
                    return true;

                foreach (var pair in dictionary)
                {
                    if (string.Equals(pair.Key, segment, StringComparison.OrdinalIgnoreCase))
                    {
                        value = pair.Value;
                        return true;
                    }
                }

                value = null;
                return false;

            case IDictionary legacyDictionary:
                foreach (DictionaryEntry entry in legacyDictionary)
                {
                    if (entry.Key is string key &&
                        string.Equals(key, segment, StringComparison.OrdinalIgnoreCase))
                    {
                        value = ValueCoercion.Normalize(entry.Value);
                        return true;
                    }
                }

                value = null;
                return false;

            default:
                value = null;
                return false;
        }
    }
}
