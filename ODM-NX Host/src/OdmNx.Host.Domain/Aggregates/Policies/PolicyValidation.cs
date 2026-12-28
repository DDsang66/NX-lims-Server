using OdmNx.Host.Domain.Enums;
using OdmNx.Host.Domain.Primitives;

namespace OdmNx.Host.Domain.Aggregates.Policies;

/// <summary>策略聚合共享校验辅助。</summary>
internal static class PolicyValidation
{
    public const int PolicyKeyMaxLength = 64;
    public const int ScopeKeyMaxLength = 128;

    public static string NormalizeRequired(string? value, int maxLength, string fieldName, string emptyCode, string tooLongCode)
    {
        if (string.IsNullOrWhiteSpace(value))
            throw new DomainException($"{fieldName} must not be empty.", emptyCode);

        var trimmed = value.Trim();
        if (trimmed.Length > maxLength)
            throw new DomainException(
                $"{fieldName} length must not exceed {maxLength} characters.",
                tooLongCode);

        return trimmed;
    }

    public static string? NormalizeOptional(string? value, int maxLength, string fieldName, string tooLongCode)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;

        var trimmed = value.Trim();
        if (trimmed.Length > maxLength)
            throw new DomainException(
                $"{fieldName} length must not exceed {maxLength} characters.",
                tooLongCode);

        return trimmed;
    }

    public static string NormalizeScopeKey(RuleSetScopeType scopeType, string? scopeKey)
    {
        if (scopeType == RuleSetScopeType.Global)
            return string.Empty;

        return NormalizeRequired(
            scopeKey,
            ScopeKeyMaxLength,
            "Scope key",
            "POLICY_SCOPE_KEY_EMPTY",
            "POLICY_SCOPE_KEY_TOO_LONG");
    }

    public static TEnum ValidateEnum<TEnum>(TEnum value, string code) where TEnum : struct, Enum
    {
        if (!Enum.IsDefined(value))
            throw new DomainException($"Enum value for {typeof(TEnum).Name} is not defined.", code);

        return value;
    }
}
