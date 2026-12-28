using OdmNx.Host.Application.Contracts;
using OdmNx.Host.Domain.Enums;

namespace OdmNx.Host.Application.Orchestration;

/// <summary>
/// 能力提供者引用解析辅助：把配置/请求中的字符串引用归一化为
/// <c>{Standard|StandardFamily|ProcedureProfile}:{scopeKey}</c>。
/// </summary>
internal static class CapabilityProviderReference
{
    /// <summary>解析提供者引用；格式非法或作用域类型不支持时返回 false。</summary>
    public static bool TryParse(
        string? raw,
        out CapabilityProviderKind kind,
        out string scopeKey)
    {
        kind = default;
        scopeKey = string.Empty;
        if (string.IsNullOrWhiteSpace(raw))
            return false;

        var trimmed = raw.Trim();
        var separator = trimmed.IndexOf(':');
        if (separator <= 0 || separator == trimmed.Length - 1)
            return false;

        var kindText = trimmed[..separator].Trim();
        var key = trimmed[(separator + 1)..].Trim();
        if (key.Length == 0)
            return false;

        if (string.Equals(kindText, nameof(CapabilityProviderKind.Standard), StringComparison.OrdinalIgnoreCase))
            kind = CapabilityProviderKind.Standard;
        else if (string.Equals(kindText, nameof(CapabilityProviderKind.StandardFamily), StringComparison.OrdinalIgnoreCase))
            kind = CapabilityProviderKind.StandardFamily;
        else if (string.Equals(kindText, nameof(CapabilityProviderKind.ProcedureProfile), StringComparison.OrdinalIgnoreCase))
            kind = CapabilityProviderKind.ProcedureProfile;
        else
            return false;

        scopeKey = key;
        return true;
    }

    /// <summary>构造稳定提供者引用。</summary>
    public static string Format(CapabilityProviderKind kind, string scopeKey) => $"{kind}:{scopeKey}";

    /// <summary>把能力提供者作用域类型映射为规则集发布作用域类型。</summary>
    public static RuleSetScopeType ToRuleSetScopeType(CapabilityProviderKind kind)
        => kind switch
        {
            CapabilityProviderKind.Standard => RuleSetScopeType.Standard,
            CapabilityProviderKind.StandardFamily => RuleSetScopeType.StandardFamily,
            CapabilityProviderKind.ProcedureProfile => RuleSetScopeType.ProcedureProfile,
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unsupported capability provider kind.")
        };
}
