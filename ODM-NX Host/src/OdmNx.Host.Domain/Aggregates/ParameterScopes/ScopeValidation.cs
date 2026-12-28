using OdmNx.Host.Domain.Enums;
using OdmNx.Host.Domain.Primitives;

namespace OdmNx.Host.Domain.Aggregates.ParameterScopes;

/// <summary>
/// 参数作用域聚合共享的文本/枚举/能力校验辅助。
/// </summary>
internal static class ScopeValidation
{
    public const int NameMaxLength = 256;
    public const int DescriptionMaxLength = 2000;
    public const int RuleSetRefMaxLength = 128;
    public const int CapabilityMaxLength = 64;

    /// <summary>校验并归一化必填名称。</summary>
    public static string NormalizeName(string? value, string fieldName)
    {
        if (string.IsNullOrWhiteSpace(value))
            throw new DomainException($"{fieldName} must not be empty.", "SCOPE_NAME_EMPTY");

        var trimmed = value.Trim();
        if (trimmed.Length > NameMaxLength)
            throw new DomainException(
                $"{fieldName} length must not exceed {NameMaxLength} characters.",
                "SCOPE_NAME_TOO_LONG");

        return trimmed;
    }

    /// <summary>归一化可选描述。</summary>
    public static string? NormalizeDescription(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;

        var trimmed = value.Trim();
        if (trimmed.Length > DescriptionMaxLength)
            throw new DomainException(
                $"Description length must not exceed {DescriptionMaxLength} characters.",
                "SCOPE_DESCRIPTION_TOO_LONG");

        return trimmed;
    }

    /// <summary>归一化可选规则集引用（Phase 6 将替换/映射为作用域快照发布引用）。</summary>
    public static string? NormalizeRuleSetRef(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;

        var trimmed = value.Trim();
        if (trimmed.Length > RuleSetRefMaxLength)
            throw new DomainException(
                $"Rule set reference length must not exceed {RuleSetRefMaxLength} characters.",
                "SCOPE_RULESET_REF_TOO_LONG");

        return trimmed;
    }

    /// <summary>校验作用域状态枚举合法。</summary>
    public static ScopeStatus ValidateStatus(ScopeStatus status)
    {
        if (!Enum.IsDefined(status))
            throw new DomainException("Scope status is not defined.", "SCOPE_STATUS_INVALID");

        return status;
    }

    /// <summary>归一化能力集合：去空白、限长、去重（忽略大小写）。</summary>
    public static List<string> NormalizeCapabilities(IEnumerable<string>? capabilities)
    {
        var result = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (capabilities == null)
            return result;

        foreach (var capability in capabilities)
        {
            if (string.IsNullOrWhiteSpace(capability))
                throw new DomainException("Capability name must not be empty.", "SCOPE_CAPABILITY_EMPTY");

            var trimmed = capability.Trim();
            if (trimmed.Length > CapabilityMaxLength)
                throw new DomainException(
                    $"Capability name length must not exceed {CapabilityMaxLength} characters.",
                    "SCOPE_CAPABILITY_TOO_LONG");

            if (seen.Add(trimmed))
                result.Add(trimmed);
        }

        return result;
    }

    /// <summary>向能力集合添加一个能力；重复时幂等返回 false。</summary>
    public static bool AddCapability(List<string> capabilities, string? capability)
    {
        if (string.IsNullOrWhiteSpace(capability))
            throw new DomainException("Capability name must not be empty.", "SCOPE_CAPABILITY_EMPTY");

        var normalized = NormalizeCapabilities(new[] { capability })[0];
        if (capabilities.Any(existing => string.Equals(existing, normalized, StringComparison.OrdinalIgnoreCase)))
            return false;

        capabilities.Add(normalized);
        return true;
    }

    /// <summary>从能力集合移除能力；不存在返回 false。</summary>
    public static bool RemoveCapability(List<string> capabilities, string? capability)
    {
        if (string.IsNullOrWhiteSpace(capability))
            return false;

        var trimmed = capability.Trim();
        var existing = capabilities.FirstOrDefault(item =>
            string.Equals(item, trimmed, StringComparison.OrdinalIgnoreCase));
        return existing is not null && capabilities.Remove(existing);
    }
}
