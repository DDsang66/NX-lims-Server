using OdmNx.Host.Domain.Enums;
using OdmNx.Host.Domain.Primitives;
using OdmNx.Host.Domain.ValueObjects;

namespace OdmNx.Host.Domain.Aggregates.ParamDefinitions;

/// <summary>
/// 全局参数定义聚合根：参数总表中的唯一权威定义。
/// 只描述“参数是什么”（名称、类型、单位、精度、展示、允许值、状态），
/// 不保存标准/测试项/买家专属的默认值或计算规则。
/// </summary>
public sealed class ParamDefinition : AuditableAggregateRoot<ParamDefinitionId>
{
    /// <summary>展示名最大长度。</summary>
    public const int DisplayNameMaxLength = 256;

    /// <summary>描述最大长度。</summary>
    public const int DescriptionMaxLength = 2000;

    /// <summary>单位最大长度。</summary>
    public const int UnitMaxLength = 64;

    /// <summary>允许的最大小数位数。</summary>
    public const int MaxPrecision = 28;

    private readonly List<object?> _allowedValues = new();

    private ParamDefinition()
    {
    }

    private ParamDefinition(
        ParamDefinitionId id,
        ParamValueType valueType,
        string displayName,
        string? description,
        string? unit,
        int? precision,
        IEnumerable<object?>? allowedValues)
        : base(id)
    {
        ValueType = valueType;
        DisplayName = displayName;
        Description = description;
        Unit = unit;
        Precision = precision;
        Status = ParamDefinitionStatus.Draft;

        if (allowedValues != null)
        {
            foreach (var value in allowedValues)
            {
                if (value is null)
                    throw new DomainException("Allowed values must not contain null.", "PARAM_ALLOWED_VALUE_NULL");

                _allowedValues.Add(value);
            }
        }
    }

    /// <summary>参数名（与标识一致，创建后不可变）。</summary>
    public string ParamName => Id.Value;

    /// <summary>抽象值类型。</summary>
    public ParamValueType ValueType { get; private set; }

    /// <summary>单位（可选，如 ℃、mm、%）。</summary>
    public string? Unit { get; private set; }

    /// <summary>小数位数（可选，0..28）。</summary>
    public int? Precision { get; private set; }

    /// <summary>展示名称。</summary>
    public string DisplayName { get; private set; } = string.Empty;

    /// <summary>描述说明（可选）。</summary>
    public string? Description { get; private set; }

    /// <summary>允许值集合（只读视图，空集合表示未限制）。</summary>
    public IReadOnlyList<object?> AllowedValues => _allowedValues.AsReadOnly();

    /// <summary>当前生命周期状态。</summary>
    public ParamDefinitionStatus Status { get; private set; }

    /// <summary>是否处于启用状态。</summary>
    public bool IsActive => Status == ParamDefinitionStatus.Active;

    /// <summary>
    /// 创建参数定义（初始状态为 Draft）。
    /// </summary>
    public static ParamDefinition Create(
        ParamDefinitionId id,
        ParamValueType valueType,
        string? displayName = null,
        string? description = null,
        string? unit = null,
        int? precision = null,
        IEnumerable<object?>? allowedValues = null)
    {
        ArgumentNullException.ThrowIfNull(id);
        ValidateValueType(valueType);
        ValidatePrecision(precision);

        var normalizedDisplayName = NormalizeDisplayName(displayName, id.Value);
        var normalizedDescription = NormalizeOptionalText(description, DescriptionMaxLength, "Description");
        var normalizedUnit = NormalizeOptionalText(unit, UnitMaxLength, "Unit");

        return new ParamDefinition(
            id,
            valueType,
            normalizedDisplayName,
            normalizedDescription,
            normalizedUnit,
            precision,
            allowedValues);
    }

    /// <summary>
    /// 更新参数定义元数据；已废弃参数不可再修改。
    /// </summary>
    public void UpdateDetails(
        ParamValueType valueType,
        string? displayName,
        string? description,
        string? unit,
        int? precision,
        IEnumerable<object?>? allowedValues)
    {
        EnsureNotDeprecated("update");

        ValidateValueType(valueType);
        ValidatePrecision(precision);

        var normalizedDisplayName = NormalizeDisplayName(displayName, Id.Value);
        var normalizedDescription = NormalizeOptionalText(description, DescriptionMaxLength, "Description");
        var normalizedUnit = NormalizeOptionalText(unit, UnitMaxLength, "Unit");

        var updatedValues = new List<object?>();
        if (allowedValues != null)
        {
            foreach (var value in allowedValues)
            {
                if (value is null)
                    throw new DomainException("Allowed values must not contain null.", "PARAM_ALLOWED_VALUE_NULL");

                updatedValues.Add(value);
            }
        }

        ValueType = valueType;
        DisplayName = normalizedDisplayName;
        Description = normalizedDescription;
        Unit = normalizedUnit;
        Precision = precision;

        _allowedValues.Clear();
        _allowedValues.AddRange(updatedValues);
    }

    /// <summary>
    /// 启用当前参数定义（Draft → Active；已废弃不可启用；重复启用幂等）。
    /// </summary>
    public void Activate()
    {
        if (Status == ParamDefinitionStatus.Deprecated)
            throw new DomainException(
                $"Deprecated parameter definition '{ParamName}' cannot be activated.",
                "PARAM_DEFINITION_DEPRECATED");

        Status = ParamDefinitionStatus.Active;
    }

    /// <summary>
    /// 废弃当前参数定义（幂等）。
    /// </summary>
    public void Deprecate()
    {
        Status = ParamDefinitionStatus.Deprecated;
    }

    /// <summary>
    /// 确保当前定义未被废弃，否则抛出领域异常。
    /// </summary>
    private void EnsureNotDeprecated(string action)
    {
        if (Status == ParamDefinitionStatus.Deprecated)
            throw new DomainException(
                $"Deprecated parameter definition '{ParamName}' cannot be {action}d.",
                "PARAM_DEFINITION_DEPRECATED");
    }

    /// <summary>
    /// 校验值类型必须为已定义枚举值。
    /// </summary>
    private static void ValidateValueType(ParamValueType valueType)
    {
        if (!Enum.IsDefined(valueType))
            throw new DomainException("Parameter value type is not defined.", "PARAM_VALUE_TYPE_INVALID");
    }

    /// <summary>
    /// 校验精度范围 0..28。
    /// </summary>
    private static void ValidatePrecision(int? precision)
    {
        if (precision is < 0 or > MaxPrecision)
            throw new DomainException(
                $"Parameter precision must be between 0 and {MaxPrecision}.",
                "PARAM_PRECISION_OUT_OF_RANGE");
    }

    /// <summary>
    /// 归一化展示名：空白时回退为参数名，并校验最大长度。
    /// </summary>
    private static string NormalizeDisplayName(string? displayName, string fallbackName)
    {
        var trimmed = string.IsNullOrWhiteSpace(displayName) ? fallbackName : displayName.Trim();
        if (trimmed.Length > DisplayNameMaxLength)
            throw new DomainException(
                $"Display name length must not exceed {DisplayNameMaxLength} characters.",
                "PARAM_DISPLAY_NAME_TOO_LONG");

        return trimmed;
    }

    /// <summary>
    /// 归一化可选文本：空白转 null，并校验最大长度。
    /// </summary>
    private static string? NormalizeOptionalText(string? value, int maxLength, string fieldName)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;

        var trimmed = value.Trim();
        if (trimmed.Length > maxLength)
            throw new DomainException(
                $"{fieldName} length must not exceed {maxLength} characters.",
                "PARAM_TEXT_TOO_LONG");

        return trimmed;
    }
}
