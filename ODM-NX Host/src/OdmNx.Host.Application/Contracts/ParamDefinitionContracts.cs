using OdmNx.Host.Domain.Enums;

namespace OdmNx.Host.Application.Contracts;

/// <summary>
/// 参数定义对外传输模型。
/// </summary>
public sealed record ParamDefinitionDto(
    string ParamName,
    ParamValueType ValueType,
    string? Unit,
    int? Precision,
    string DisplayName,
    string? Description,
    IReadOnlyList<object?> AllowedValues,
    ParamDefinitionStatus Status,
    DateTime CreatedAtUtc,
    DateTime? UpdatedAtUtc);

/// <summary>
/// 创建参数定义命令。
/// </summary>
public sealed record CreateParamDefinitionCommand(
    string ParamName,
    ParamValueType ValueType,
    string? DisplayName = null,
    string? Description = null,
    string? Unit = null,
    int? Precision = null,
    IReadOnlyList<object?>? AllowedValues = null);

/// <summary>
/// 更新参数定义元数据命令（参数名不可修改）。
/// </summary>
public sealed record UpdateParamDefinitionCommand(
    ParamValueType ValueType,
    string? DisplayName = null,
    string? Description = null,
    string? Unit = null,
    int? Precision = null,
    IReadOnlyList<object?>? AllowedValues = null);
