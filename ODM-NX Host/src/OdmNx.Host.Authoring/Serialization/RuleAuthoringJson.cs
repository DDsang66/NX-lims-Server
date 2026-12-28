using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using OdmNx.ParamEngine.Core.Evaluation;

namespace OdmNx.Host.Authoring.Serialization;

/// <summary>
/// Authoring 规范 JSON 序列化配置与哈希辅助。
/// 规范写入固定 camelCase、忽略 null 可选字段、无缩进，确保同一 AST 生成稳定文本。
/// </summary>
public static class RuleAuthoringJson
{
    /// <summary>Authoring 使用的 JSON 配置（与 Core 交换协议兼容）。</summary>
    public static JsonSerializerOptions Options { get; } = CreateOptions();

    private static JsonSerializerOptions CreateOptions()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web)
        {
            PropertyNameCaseInsensitive = true,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            WriteIndented = false,
            ReadCommentHandling = JsonCommentHandling.Disallow,
            AllowTrailingCommas = false
        };
        options.Converters.Add(new JsonStringEnumConverter());
        return options;
    }

    /// <summary>将规则集快照写为规范 JSON 文本。</summary>
    public static string SerializeCanonical(RuleSetSnapshot snapshot)
        => JsonSerializer.Serialize(snapshot, Options);

    /// <summary>计算规范 JSON 的内容 SHA-256（小写十六进制）。</summary>
    public static string ComputeContentHash(string canonicalJson)
        => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonicalJson))).ToLowerInvariant();

    /// <summary>反序列化 Core RuleSetSnapshot。</summary>
    public static RuleSetSnapshot? DeserializeSnapshot(string json)
        => JsonSerializer.Deserialize<RuleSetSnapshot>(json, Options);

    /// <summary>判断 JSON 文本是否为合法规则集快照结构（不执行 RuleSetValidator）。</summary>
    public static bool TryDeserializeSnapshot(string? json, out RuleSetSnapshot? snapshot, out string? error)
    {
        snapshot = null;
        error = null;
        if (string.IsNullOrWhiteSpace(json))
        {
            error = "Rule set JSON must not be empty.";
            return false;
        }

        try
        {
            snapshot = JsonSerializer.Deserialize<RuleSetSnapshot>(json, Options);
            if (snapshot is null)
            {
                error = "Rule set JSON deserialized to null.";
                return false;
            }

            return true;
        }
        catch (JsonException ex)
        {
            error = $"Invalid rule set JSON: {ex.Message}";
            return false;
        }
        catch (NotSupportedException ex)
        {
            error = $"Unsupported rule set JSON: {ex.Message}";
            return false;
        }
    }
}
