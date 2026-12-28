using OdmNx.Host.Domain.Primitives;

namespace OdmNx.Host.Domain.Aggregates.Buyers;

/// <summary>
/// 买家/套餐/套餐行/买家策略聚合共享的文本与集合校验辅助。
/// </summary>
internal static class BuyerValidation
{
    public const int NameMaxLength = 256;
    public const int DescriptionMaxLength = 2000;
    public const int PackageMenuNameMaxLength = 256;
    public const int PackageCodeMaxLength = 64;
    public const int VersionMaxLength = 64;
    public const int PolicyKeyMaxLength = 64;
    public const int RuleSetRefMaxLength = 128;
    public const int TargetScopeMaxLength = 128;
    public const int TargetParameterMaxLength = 128;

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

    public static List<string> NormalizeTargetParameters(IEnumerable<string>? values)
    {
        var result = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (values == null)
            return result;

        foreach (var value in values)
        {
            var normalized = NormalizeRequired(
                value,
                TargetParameterMaxLength,
                "Target parameter",
                "BUYER_POLICY_TARGET_EMPTY",
                "BUYER_POLICY_TARGET_TOO_LONG");
            if (seen.Add(normalized))
                result.Add(normalized);
        }

        return result;
    }

    public static int? ValidatePriority(int? priority)
    {
        if (priority is < 0)
            throw new DomainException("Package line priority must be >= 0.", "BUYER_PACKAGE_LINE_PRIORITY_INVALID");

        return priority;
    }

    public static TEnum ValidateEnum<TEnum>(TEnum value, string code) where TEnum : struct, Enum
    {
        if (!Enum.IsDefined(value))
            throw new DomainException($"Enum value for {typeof(TEnum).Name} is not defined.", code);

        return value;
    }
}
