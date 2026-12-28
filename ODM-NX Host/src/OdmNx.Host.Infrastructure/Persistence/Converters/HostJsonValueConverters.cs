using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace OdmNx.Host.Infrastructure.Persistence.Converters;

/// <summary>
/// 新宿主库内 JSON 字段的统一序列化配置与 EF 值转换器/比较器工厂。
/// 用于值对象、集合、策略配置等复杂值的持久化。
/// </summary>
public static class HostJsonValueConverters
{
    /// <summary>宿主持久化默认 JSON 配置：camelCase、枚举字符串、大小写不敏感读取。</summary>
    public static JsonSerializerOptions DefaultOptions { get; } = CreateOptions();

    /// <summary>
    /// 创建持久化用 JSON 序列化配置。
    /// </summary>
    public static JsonSerializerOptions CreateOptions()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web)
        {
            PropertyNameCaseInsensitive = true,
            ReadCommentHandling = JsonCommentHandling.Disallow,
            AllowTrailingCommas = false
        };
        options.Converters.Add(new JsonStringEnumConverter());
        return options;
    }

    /// <summary>
    /// 为引用类型创建 EF JSON 值转换器（对象 ↔ JSON 字符串）。
    /// </summary>
    public static ValueConverter<T, string> CreateConverter<T>(JsonSerializerOptions? options = null)
        where T : class
    {
        var serializerOptions = options ?? DefaultOptions;
        return new ValueConverter<T, string>(
            value => JsonSerializer.Serialize(value, serializerOptions),
            json => JsonSerializer.Deserialize<T>(json, serializerOptions)!);
    }

    /// <summary>
    /// 为引用类型创建 EF 值比较器：以 JSON 字符串作为相等/哈希依据，快照通过反序列化深拷贝。
    /// </summary>
    public static ValueComparer<T> CreateComparer<T>(JsonSerializerOptions? options = null)
        where T : class
    {
        var serializerOptions = options ?? DefaultOptions;
        return new ValueComparer<T>(
            (left, right) => Serialize(left, serializerOptions) == Serialize(right, serializerOptions),
            value => Serialize(value, serializerOptions).GetHashCode(),
            value => JsonSerializer.Deserialize<T>(Serialize(value, serializerOptions), serializerOptions)!);
    }

    /// <summary>
    /// 反序列化 JSON 数组为普通 CLR 值列表（递归去除 JsonElement，保持数字/布尔/字符串语义）。
    /// </summary>
    public static List<object?> DeserializeObjectList(string json)
    {
        using var document = JsonDocument.Parse(json);
        if (document.RootElement.ValueKind != JsonValueKind.Array)
            return new List<object?>();

        return document.RootElement.EnumerateArray().Select(NormalizeElement).ToList();
    }

    /// <summary>
    /// 把 JsonElement 递归归一化为 CLR 标量/列表/字典，避免 JsonElement 泄露到领域层。
    /// </summary>
    public static object? NormalizeElement(JsonElement element)
    {
        return element.ValueKind switch
        {
            JsonValueKind.Null or JsonValueKind.Undefined => null,
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            JsonValueKind.String => element.GetString(),
            JsonValueKind.Number when element.TryGetInt64(out var longValue) => longValue,
            JsonValueKind.Number when element.TryGetDecimal(out var decimalValue) => decimalValue,
            JsonValueKind.Number => element.GetDouble(),
            JsonValueKind.Array => element.EnumerateArray().Select(NormalizeElement).ToList(),
            JsonValueKind.Object => element.EnumerateObject().ToDictionary(
                property => property.Name,
                property => NormalizeElement(property.Value),
                StringComparer.OrdinalIgnoreCase),
            _ => element.ToString()
        };
    }

    /// <summary>
    /// 创建 JSON 数组 ↔ 普通 CLR 对象列表（List&lt;object?&gt;）的 EF 值转换器。
    /// </summary>
    public static ValueConverter<List<object?>, string> CreateObjectListConverter(
        JsonSerializerOptions? options = null)
    {
        var serializerOptions = options ?? DefaultOptions;
        return new ValueConverter<List<object?>, string>(
            values => JsonSerializer.Serialize(values, serializerOptions),
            json => DeserializeObjectList(json));
    }

    /// <summary>
    /// 创建 object 列表的 EF 值比较器：以 JSON 文本比较，快照通过归一化反序列化生成普通 CLR 值。
    /// </summary>
    public static ValueComparer<List<object?>> CreateObjectListComparer(
        JsonSerializerOptions? options = null)
    {
        var serializerOptions = options ?? DefaultOptions;
        return new ValueComparer<List<object?>>(
            (left, right) => Serialize(left, serializerOptions) == Serialize(right, serializerOptions),
            value => Serialize(value, serializerOptions).GetHashCode(),
            value => SnapshotObjectList(value, serializerOptions));
    }

    /// <summary>
    /// 生成 object 列表快照：通过 JSON 归一化实现深拷贝。
    /// </summary>
    private static List<object?> SnapshotObjectList(
        List<object?>? value,
        JsonSerializerOptions options)
        => value is null
            ? new List<object?>()
            : DeserializeObjectList(JsonSerializer.Serialize(value, options));

    /// <summary>
    /// 把任意 CLR 值序列化为 JSON 文本；null 保持 null。
    /// </summary>
    public static string? SerializeAny(object? value, JsonSerializerOptions? options = null)
        => value is null
            ? null
            : JsonSerializer.Serialize(value, options ?? DefaultOptions);

    /// <summary>
    /// 把 JSON 文本归一化反序列化为普通 CLR 标量/列表/字典；null 保持 null。
    /// </summary>
    public static object? DeserializeAny(string? json, JsonSerializerOptions? options = null)
    {
        if (string.IsNullOrEmpty(json))
            return null;

        using var document = JsonDocument.Parse(json);
        return NormalizeElement(document.RootElement);
    }

    /// <summary>
    /// 创建任意 CLR 值 ↔ JSON 文本的 EF 值转换器（用于默认值等任意值字段）。
    /// </summary>
    public static ValueConverter<object?, string?> CreateAnyConverter(JsonSerializerOptions? options = null)
    {
        var serializerOptions = options ?? DefaultOptions;
        return new ValueConverter<object?, string?>(
            value => SerializeAny(value, serializerOptions),
            json => DeserializeAny(json, serializerOptions));
    }

    /// <summary>
    /// 创建任意 CLR 值的 EF 值比较器：按 JSON 文本比较并做归一化快照。
    /// </summary>
    public static ValueComparer<object?> CreateAnyComparer(JsonSerializerOptions? options = null)
    {
        var serializerOptions = options ?? DefaultOptions;
        return new ValueComparer<object?>(
            (left, right) => SerializeAny(left, serializerOptions) == SerializeAny(right, serializerOptions),
            value => (SerializeAny(value, serializerOptions) ?? string.Empty).GetHashCode(),
            value => DeserializeAny(SerializeAny(value, serializerOptions), serializerOptions));
    }

    /// <summary>
    /// 序列化辅助：null 转为 JSON null 字符串，避免比较器空引用。
    /// </summary>
    private static string Serialize<T>(T? value, JsonSerializerOptions options)
        => JsonSerializer.Serialize(value, options);
}
