using System.Collections;
using System.Globalization;
using System.Text.Json;

namespace OdmNx.ParamEngine.Core.Evaluation;

/// <summary>
/// Centralized conversion rules for literal and condition values.
/// Kept in the core so every host adapter produces the same comparison semantics.
/// </summary>
public static class ValueCoercion
{
    /// <summary>
    /// 判断值是否为空或未定义（CLR null 或 JSON null/undefined）。
    /// </summary>
    public static bool IsNullish(object? value) => value switch
    {
        null => true,
        JsonElement { ValueKind: JsonValueKind.Null or JsonValueKind.Undefined } => true,
        _ => false
    };

    /// <summary>
    /// 把 JsonElement 递归转换为普通 CLR 值（字符串、数值、布尔、字典、列表），便于宿主直接消费。
    /// </summary>
    public static object? Normalize(object? value)
    {
        if (value is not JsonElement element)
            return value;

        return element.ValueKind switch
        {
            JsonValueKind.Null or JsonValueKind.Undefined => null,
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            JsonValueKind.String => element.GetString(),
            JsonValueKind.Number when element.TryGetInt64(out var longValue) => longValue,
            JsonValueKind.Number when element.TryGetDecimal(out var decimalValue) => decimalValue,
            JsonValueKind.Number => element.GetDouble(),
            JsonValueKind.Array => element.EnumerateArray().Select(item => Normalize(item)).ToList(),
            JsonValueKind.Object => element.EnumerateObject().ToDictionary(
                property => property.Name,
                property => Normalize(property.Value),
                StringComparer.OrdinalIgnoreCase),
            _ => element.ToString()
        };
    }

    /// <summary>
    /// 判断解析后的值是否“空”：null、空白字符串、空集合或空 JSON 对象/数组。
    /// </summary>
    public static bool IsEmptyValue(object? value)
    {
        if (IsNullish(value))
            return true;

        switch (value)
        {
            case string text:
                return string.IsNullOrWhiteSpace(text);
            case JsonElement { ValueKind: JsonValueKind.String } element:
                return string.IsNullOrWhiteSpace(element.GetString());
            case JsonElement { ValueKind: JsonValueKind.Array } element:
                return element.GetArrayLength() == 0;
            case JsonElement { ValueKind: JsonValueKind.Object } element:
                return !element.EnumerateObject().Any();
            case IDictionary dictionary:
                return dictionary.Count == 0;
            case ICollection collection:
                return collection.Count == 0;
            case IEnumerable enumerable when value is not string:
                var enumerator = enumerable.GetEnumerator();
                try
                {
                    return !enumerator.MoveNext();
                }
                finally
                {
                    (enumerator as IDisposable)?.Dispose();
                }
            default:
                return false;
        }
    }

    /// <summary>
    /// 尝试把值枚举为集合（数组、列表、IEnumerable 或 JSON 数组），字符串不视为集合。
    /// </summary>
    public static bool TryEnumerateCollection(object? value, out IReadOnlyList<object?> items)
    {
        items = Array.Empty<object?>();
        if (IsNullish(value) || value is string)
            return false;

        if (value is JsonElement element)
        {
            if (element.ValueKind != JsonValueKind.Array)
                return false;

            items = element.EnumerateArray().Select(item => Normalize(item)).ToList();
            return true;
        }

        if (value is IEnumerable enumerable)
        {
            var list = new List<object?>();
            foreach (var item in enumerable)
                list.Add(Normalize(item));

            items = list;
            return true;
        }

        return false;
    }

    /// <summary>
    /// 尝试把值转换为 decimal；支持常见数值类型、可解析数字字符串和 JsonElement。
    /// </summary>
    public static bool TryToDecimal(object? value, out decimal result)
    {
        result = 0;
        if (IsNullish(value))
            return false;

        switch (value)
        {
            case decimal d:
                result = d;
                return true;
            case int i:
                result = i;
                return true;
            case long l:
                result = l;
                return true;
            case short s:
                result = s;
                return true;
            case byte b:
                result = b;
                return true;
            case double dbl when !double.IsNaN(dbl) && !double.IsInfinity(dbl):
                result = (decimal)dbl;
                return true;
            case float f when !float.IsNaN(f) && !float.IsInfinity(f):
                result = (decimal)f;
                return true;
            case JsonElement element:
                if (element.ValueKind == JsonValueKind.Number && element.TryGetDecimal(out result))
                    return true;
                if (element.ValueKind == JsonValueKind.String &&
                    decimal.TryParse(element.GetString(), NumberStyles.Any,
                        CultureInfo.InvariantCulture, out result))
                    return true;
                return false;
            case string text:
                return decimal.TryParse(text, NumberStyles.Any,
                    CultureInfo.InvariantCulture, out result);
            default:
                return false;
        }
    }

    /// <summary>
    /// 尝试把值解析为 DateTime，支持 DateTime、DateTimeOffset 和 RoundtripKind 格式字符串。
    /// </summary>
    public static bool TryToDateTime(object? value, out DateTime result)
        => TryToDateTime(value, null, out result);

    /// <summary>
    /// 尝试把值解析为 DateTime；提供 <paramref name="exactFormat"/> 时按 InvariantCulture 严格解析，
    /// 避免通用解析对歧义日期格式（如 01/02/2026）的猜测；DateTimeOffset 统一转为 UTC。
    /// </summary>
    public static bool TryToDateTime(object? value, string? exactFormat, out DateTime result)
    {
        result = default;
        if (IsNullish(value))
            return false;

        switch (value)
        {
            case DateTime dt:
                result = dt;
                return true;
            case DateTimeOffset dto:
                result = dto.UtcDateTime;
                return true;
            case JsonElement { ValueKind: JsonValueKind.String } element:
                return TryParseDateString(element.GetString(), exactFormat, out result);
            case string text:
                return TryParseDateString(text, exactFormat, out result);
            default:
                return false;
        }
    }

    /// <summary>
    /// 按可选精确格式解析日期字符串；未提供格式时使用 InvariantCulture + RoundtripKind 通用解析。
    /// </summary>
    private static bool TryParseDateString(string? text, string? exactFormat, out DateTime result)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            result = default;
            return false;
        }

        if (!string.IsNullOrEmpty(exactFormat))
        {
            return DateTime.TryParseExact(
                text,
                exactFormat,
                CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind,
                out result);
        }

        return DateTime.TryParse(
            text,
            CultureInfo.InvariantCulture,
            DateTimeStyles.RoundtripKind,
            out result);
    }

    /// <summary>
    /// 尝试把值解析为布尔值，支持 bool、true/false 字符串及对应 JsonElement。
    /// </summary>
    public static bool TryToBoolean(object? value, out bool result)
    {
        result = false;
        if (IsNullish(value))
            return false;

        switch (value)
        {
            case bool b:
                result = b;
                return true;
            case JsonElement { ValueKind: JsonValueKind.True }:
                result = true;
                return true;
            case JsonElement { ValueKind: JsonValueKind.False }:
                result = false;
                return true;
            case JsonElement { ValueKind: JsonValueKind.String } element:
                return bool.TryParse(element.GetString(), out result);
            case string text:
                return bool.TryParse(text, out result);
            default:
                return false;
        }
    }

    /// <summary>
    /// 把值转换为与区域设置无关的字符串；null/空值返回 null。
    /// </summary>
    public static string? ToInvariantString(object? value)
    {
        if (IsNullish(value))
            return null;

        return value switch
        {
            string text => text,
            JsonElement element when element.ValueKind == JsonValueKind.String => element.GetString(),
            JsonElement element => element.ToString(),
            IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
            _ => value!.ToString()
        };
    }

    /// <summary>
    /// 按统一类型优先级比较两个值是否相等：空值 → 布尔 → 数值 → 日期 → 集合/字典深度比较 → 字符串（忽略大小写）。
    /// </summary>
    public static bool ValuesEqual(object? left, object? right)
        => ValuesEqual(left, right, ignoreCase: true);

    /// <summary>
    /// 按统一类型优先级比较两个值是否相等，并支持指定字符串比较是否忽略大小写；
    /// 集合按顺序逐项递归比较，字典按键值递归比较（键忽略大小写）。
    /// </summary>
    public static bool ValuesEqual(object? left, object? right, bool ignoreCase)
        => ValuesEqual(left, right, ignoreCase, 0);

    /// <summary>
    /// 带递归深度保护的深度相等实现，避免循环引用对象导致无限递归。
    /// </summary>
    private static bool ValuesEqual(object? left, object? right, bool ignoreCase, int depth)
    {
        const int maxDepth = 32;
        if (depth > maxDepth)
            return false;

        if (IsNullish(left) || IsNullish(right))
            return IsNullish(left) && IsNullish(right);

        if (TryToBoolean(left, out var leftBool) && TryToBoolean(right, out var rightBool) &&
            (IsBooleanLike(left) || IsBooleanLike(right)))
            return leftBool == rightBool;

        if (TryToDecimal(left, out var leftDecimal) && TryToDecimal(right, out var rightDecimal))
            return leftDecimal == rightDecimal;

        if (TryToDateTime(left, out var leftDate) && TryToDateTime(right, out var rightDate))
            return leftDate == rightDate;

        if (TryGetDictionaryEntries(left, out var leftEntries) && TryGetDictionaryEntries(right, out var rightEntries))
        {
            if (leftEntries.Count != rightEntries.Count)
                return false;

            foreach (var pair in leftEntries)
            {
                if (!TryGetByKey(right, pair.Key, out var rightValue))
                    return false;

                if (!ValuesEqual(pair.Value, rightValue, ignoreCase, depth + 1))
                    return false;
            }

            return true;
        }

        if (TryEnumerateCollection(left, out var leftItems) &&
            TryEnumerateCollection(right, out var rightItems))
        {
            if (leftItems.Count != rightItems.Count)
                return false;

            for (var i = 0; i < leftItems.Count; i++)
            {
                if (!ValuesEqual(leftItems[i], rightItems[i], ignoreCase, depth + 1))
                    return false;
            }

            return true;
        }

        var comparison = ignoreCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        return string.Equals(ToInvariantString(left), ToInvariantString(right), comparison);
    }

    /// <summary>
    /// 尝试按键从字典/JSON 对象中读取值；键匹配忽略大小写。
    /// </summary>
    public static bool TryGetByKey(object? container, string key, out object? value)
    {
        value = null;
        switch (container)
        {
            case null:
                return false;

            case JsonElement element when element.ValueKind == JsonValueKind.Object:
                foreach (var property in element.EnumerateObject())
                {
                    if (string.Equals(property.Name, key, StringComparison.OrdinalIgnoreCase))
                    {
                        value = Normalize(property.Value);
                        return true;
                    }
                }

                return false;

            case IReadOnlyDictionary<string, object?> readOnlyDictionary:
                return TryFindDictionaryEntry(readOnlyDictionary, key, out value);

            case IDictionary<string, object?> dictionary:
                foreach (var pair in dictionary)
                {
                    if (string.Equals(pair.Key, key, StringComparison.OrdinalIgnoreCase))
                    {
                        value = pair.Value;
                        return true;
                    }
                }

                return false;

            case IDictionary legacyDictionary:
                foreach (DictionaryEntry entry in legacyDictionary)
                {
                    if (entry.Key is string text &&
                        string.Equals(text, key, StringComparison.OrdinalIgnoreCase))
                    {
                        value = Normalize(entry.Value);
                        return true;
                    }
                }

                return false;

            default:
                return false;
        }
    }

    /// <summary>
    /// 尝试把容器枚举为字符串键字典；支持 JSON 对象、泛型/非泛型字典。
    /// 用于深度相等比较、Contains 键判断和 IndexExpression 键查找。
    /// </summary>
    public static bool TryGetDictionaryEntries(
        object? value,
        out IReadOnlyList<KeyValuePair<string, object?>> entries)
    {
        entries = Array.Empty<KeyValuePair<string, object?>>();

        switch (value)
        {
            case null:
                return false;

            case JsonElement element when element.ValueKind == JsonValueKind.Object:
                entries = element.EnumerateObject()
                    .Select(property => new KeyValuePair<string, object?>(
                        property.Name,
                        Normalize(property.Value)))
                    .ToList();
                return true;

            case IReadOnlyDictionary<string, object?> readOnlyDictionary:
                entries = readOnlyDictionary.ToList();
                return true;

            case IDictionary<string, object?> dictionary:
                entries = dictionary.ToList();
                return true;

            case IDictionary legacyDictionary:
                var list = new List<KeyValuePair<string, object?>>();
                foreach (DictionaryEntry entry in legacyDictionary)
                {
                    if (entry.Key is string text)
                        list.Add(new KeyValuePair<string, object?>(text, Normalize(entry.Value)));
                }

                entries = list;
                return true;

            default:
                return false;
        }
    }

    /// <summary>
    /// 在只读字典中按键查找，先精确匹配再忽略大小写匹配。
    /// </summary>
    private static bool TryFindDictionaryEntry(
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
    /// 判断值本身是否是布尔类型或可解析为布尔的字符串/JSON 值。
    /// </summary>
    private static bool IsBooleanLike(object? value) => value switch
    {
        bool => true,
        JsonElement { ValueKind: JsonValueKind.True or JsonValueKind.False } => true,
        JsonElement { ValueKind: JsonValueKind.String } element =>
            bool.TryParse(element.GetString(), out _),
        string text => bool.TryParse(text, out _),
        _ => false
    };
}
