using OdmNx.Host.Domain.Primitives;

namespace OdmNx.Host.Domain.ValueObjects;

/// <summary>
/// 通用作用域编码值对象基类：去首尾空白、最大长度 64、忽略大小写比较。
/// 具体标准/标准族/设备程序使用独立派生类型以避免 Id 混用。
/// </summary>
public abstract class ScopeId : ValueObject
{
    /// <summary>作用域编码最大长度。</summary>
    public const int MaxLength = 64;

    /// <summary>规范化后的编码值。</summary>
    public string Value { get; }

    /// <summary>
    /// 由派生类型提供错误码前缀。
    /// </summary>
    protected ScopeId(string value)
    {
        Value = value;
    }

    /// <summary>校验并归一化编码文本。</summary>
    protected static string Normalize(string? value, string emptyCode, string tooLongCode, string subject)
    {
        if (string.IsNullOrWhiteSpace(value))
            throw new DomainException($"{subject} must not be empty.", emptyCode);

        var trimmed = value.Trim();
        if (trimmed.Length > MaxLength)
            throw new DomainException(
                $"{subject} length must not exceed {MaxLength} characters.",
                tooLongCode);

        return trimmed;
    }

    /// <inheritdoc />
    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return GetType();
        yield return Value.ToLowerInvariant();
    }

    /// <inheritdoc />
    public override string ToString() => Value;
}

/// <summary>标准标识。</summary>
public sealed class StandardId : ScopeId
{
    private StandardId(string value) : base(value)
    {
    }

    /// <summary>创建标准标识。</summary>
    public static StandardId Create(string? value)
        => new(Normalize(value, "STANDARD_ID_EMPTY", "STANDARD_ID_TOO_LONG", "Standard id"));
}

/// <summary>标准代码（人工可读标准编号，如 ISO 12945-1:2020；与系统 StandardId 分离）。</summary>
public sealed class StandardCode : ValueObject
{
    /// <summary>标准代码最大长度。</summary>
    public const int MaxLength = 128;

    /// <summary>规范化后的标准代码。</summary>
    public string Value { get; }

    private StandardCode(string value)
    {
        Value = value;
    }

    /// <summary>创建标准代码（去首尾空白、必填、限长）。</summary>
    public static StandardCode Create(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            throw new DomainException("Standard code must not be empty.", "STANDARD_CODE_EMPTY");

        var trimmed = value.Trim();
        if (trimmed.Length > MaxLength)
            throw new DomainException(
                $"Standard code length must not exceed {MaxLength} characters.",
                "STANDARD_CODE_TOO_LONG");

        return new StandardCode(trimmed);
    }

    /// <inheritdoc />
    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return Value.ToLowerInvariant();
    }

    /// <inheritdoc />
    public override string ToString() => Value;
}

/// <summary>标准族标识。</summary>
public sealed class StandardFamilyId : ScopeId
{
    private StandardFamilyId(string value) : base(value)
    {
    }

    /// <summary>创建标准族标识。</summary>
    public static StandardFamilyId Create(string? value)
        => new(Normalize(value, "STANDARD_FAMILY_ID_EMPTY", "STANDARD_FAMILY_ID_TOO_LONG", "Standard family id"));
}

/// <summary>设备/程序配置标识。</summary>
public sealed class ProcedureProfileId : ScopeId
{
    private ProcedureProfileId(string value) : base(value)
    {
    }

    /// <summary>创建设备/程序配置标识。</summary>
    public static ProcedureProfileId Create(string? value)
        => new(Normalize(value, "PROCEDURE_PROFILE_ID_EMPTY", "PROCEDURE_PROFILE_ID_TOO_LONG", "Procedure profile id"));
}
