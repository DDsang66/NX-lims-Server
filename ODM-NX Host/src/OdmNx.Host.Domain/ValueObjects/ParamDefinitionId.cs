using OdmNx.Host.Domain.Primitives;

namespace OdmNx.Host.Domain.ValueObjects;

/// <summary>
/// 参数目录标识：以规范化后的参数名为值，比较时忽略大小写。
/// 参数定义一经创建，其参数名视为不可变身份。
/// </summary>
public sealed class ParamDefinitionId : ValueObject
{
    /// <summary>参数名最大长度。</summary>
    public const int MaxLength = 128;

    /// <summary>参数名原始显示值（已去除首尾空白）。</summary>
    public string Value { get; }

    private ParamDefinitionId(string value)
    {
        Value = value;
    }

    /// <summary>
    /// 从参数名创建标识；空白或超长时抛出 <see cref="DomainException"/>。
    /// </summary>
    public static ParamDefinitionId Create(string? paramName)
    {
        if (string.IsNullOrWhiteSpace(paramName))
            throw new DomainException("Parameter name must not be empty.", "PARAM_DEFINITION_NAME_EMPTY");

        var trimmed = paramName.Trim();
        if (trimmed.Length > MaxLength)
            throw new DomainException(
                $"Parameter name length must not exceed {MaxLength} characters.",
                "PARAM_DEFINITION_NAME_TOO_LONG");

        return new ParamDefinitionId(trimmed);
    }

    /// <summary>
    /// 参数名比较忽略大小写。
    /// </summary>
    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return Value.ToLowerInvariant();
    }

    /// <summary>返回参数名显示文本。</summary>
    public override string ToString() => Value;
}
