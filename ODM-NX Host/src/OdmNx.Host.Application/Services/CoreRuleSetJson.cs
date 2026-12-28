using System.Text.Json;
using OdmNx.ParamEngine.Core.Evaluation;
using OdmNx.ParamEngine.Core.Expressions;
using OdmNx.ParamEngine.Core.Validation;

namespace OdmNx.Host.Application.Services;

/// <summary>
/// Core 规则集/条件 JSON 的反序列化与校验辅助：
/// 使用 Core 的 RuleSetSnapshot 多态模型与 RuleSetValidator 做发布前校验。
/// </summary>
public static class CoreRuleSetJson
{
    /// <summary>与 Core 交换协议一致的 JSON 序列化配置（Web camelCase、大小写不敏感）。</summary>
    public static JsonSerializerOptions Options { get; } = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true
    };

    /// <summary>
    /// 尝试把 JSON 反序列化为 Core <see cref="RuleSetSnapshot"/>。
    /// </summary>
    public static bool TryDeserializeRuleSet(
        string? json,
        out RuleSetSnapshot? snapshot,
        out string? error)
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

    /// <summary>
    /// 反序列化规则集 JSON；失败时抛出 <see cref="InvalidOperationException"/>（供 provider 读取存储数据时使用）。
    /// </summary>
    public static RuleSetSnapshot DeserializeRuleSet(string json)
    {
        if (!TryDeserializeRuleSet(json, out var snapshot, out var error))
            throw new InvalidOperationException(error);

        return snapshot!;
    }

    /// <summary>
    /// 校验规则集 JSON 的结构、版本一致性以及 Core 静态校验器规则。
    /// </summary>
    public static IReadOnlyList<string> ValidateRuleSet(
        string expectedVersion,
        string expectedSchemaVersion,
        string? json)
    {
        if (!TryDeserializeRuleSet(json, out var snapshot, out var error))
            return new[] { error! };

        var errors = new List<string>();
        if (!string.Equals(snapshot!.Version, expectedVersion, StringComparison.Ordinal))
        {
            errors.Add(
                $"Rule set snapshot version '{snapshot.Version}' does not match publication version '{expectedVersion}'.");
        }

        if (!string.Equals(snapshot.SchemaVersion, expectedSchemaVersion, StringComparison.Ordinal))
        {
            errors.Add(
                $"Rule set snapshot schemaVersion '{snapshot.SchemaVersion}' does not match publication schemaVersion '{expectedSchemaVersion}'.");
        }

        var validation = RuleSetValidator.Default.Validate(snapshot);
        errors.AddRange(validation.Issues.Select(issue => $"[{issue.Code}] {issue.Message}"));

        return errors;
    }

    /// <summary>
    /// 校验单个 Core 条件节点 JSON：反序列化为 ConditionNode 并通过 RuleSetValidator 做结构校验。
    /// </summary>
    public static IReadOnlyList<string> ValidateCondition(string? conditionJson)
    {
        if (string.IsNullOrWhiteSpace(conditionJson))
            return new[] { "Condition JSON must not be empty." };

        ConditionNode? node;
        try
        {
            node = JsonSerializer.Deserialize<ConditionNode>(conditionJson, Options);
        }
        catch (JsonException ex)
        {
            return new[] { $"Invalid condition JSON: {ex.Message}" };
        }
        catch (NotSupportedException ex)
        {
            return new[] { $"Unsupported condition JSON: {ex.Message}" };
        }

        if (node is null)
            return new[] { "Condition JSON deserialized to null." };

        var snapshot = new RuleSetSnapshot
        {
            Version = "policy-validation",
            SchemaVersion = RuleSetSnapshot.CurrentSchemaVersion,
            Rules = new[]
            {
                new RuleDefinition
                {
                    RuleId = "POLICY",
                    Priority = 1,
                    Condition = node
                }
            }
        };

        var validation = RuleSetValidator.Default.Validate(snapshot);
        return validation.Issues.Select(issue => $"[{issue.Code}] {issue.Message}").ToArray();
    }
}
