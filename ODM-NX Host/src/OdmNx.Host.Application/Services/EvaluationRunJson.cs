using System.Text.Json;
using System.Text.Json.Serialization;

namespace OdmNx.Host.Application.Services;

/// <summary>
/// 运行记录内部 JSON 序列化辅助：Web camelCase、枚举字符串，
/// 并把 <c>object</c> 值在反序列化时归一化为普通 CLR 标量/集合/字典。
/// </summary>
public static class EvaluationRunJson
{
    /// <summary>内部记录 JSON 配置。</summary>
    public static JsonSerializerOptions Options { get; } = CreateOptions();

    /// <summary>序列化任意运行请求/结果对象。</summary>
    public static string Serialize<T>(T value) => JsonSerializer.Serialize(value, Options);

    /// <summary>反序列化运行请求/结果对象。</summary>
    public static T Deserialize<T>(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
            throw new InvalidOperationException("Evaluation run JSON must not be empty.");

        return JsonSerializer.Deserialize<T>(json, Options)
               ?? throw new InvalidOperationException($"Evaluation run JSON could not be deserialized to {typeof(T).Name}.");
    }

    /// <summary>序列化任意值用于稳定对比。</summary>
    public static string SerializeValue(object? value) => JsonSerializer.Serialize(value, Options);

    private static JsonSerializerOptions CreateOptions()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web)
        {
            PropertyNameCaseInsensitive = true
        };
        options.Converters.Add(new JsonStringEnumConverter());
        options.Converters.Add(new NormalizedObjectConverter());
        return options;
    }

    /// <summary>把 JSON 元素递归归一化为普通 CLR 值。</summary>
    internal static object? Normalize(JsonElement element)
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
            JsonValueKind.Array => element.EnumerateArray().Select(Normalize).ToList(),
            JsonValueKind.Object => element.EnumerateObject().ToDictionary(
                property => property.Name,
                property => Normalize(property.Value),
                StringComparer.OrdinalIgnoreCase),
            _ => element.ToString()
        };
    }

    private sealed class NormalizedObjectConverter : JsonConverter<object>
    {
        public override object? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            using var document = JsonDocument.ParseValue(ref reader);
            return Normalize(document.RootElement);
        }

        public override void Write(Utf8JsonWriter writer, object value, JsonSerializerOptions options)
        {
            if (value is null)
            {
                writer.WriteNullValue();
                return;
            }

            JsonSerializer.Serialize(writer, value, value.GetType(), options);
        }
    }
}
