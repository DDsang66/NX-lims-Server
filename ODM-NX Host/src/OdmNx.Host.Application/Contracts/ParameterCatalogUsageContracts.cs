using System.Text.Json.Serialization;
using OdmNx.Host.Domain.Enums;

namespace OdmNx.Host.Application.Contracts;

/// <summary>参数在配置中的用途角色（只读派生，可多角色）。</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ParameterUsageRole
{
    /// <summary>由非控制层规则集/参数贡献产出。</summary>
    LayerOutput = 1,

    /// <summary>由 Stage 0 控制策略规则集产出。</summary>
    PolicyDerived = 2,

    /// <summary>被 TestItem 需求或绑定额外需求引用。</summary>
    RequirementOutput = 3,

    /// <summary>被条件/RequiredInputs 引用且无规则产出，需要外部输入。</summary>
    ExternalInput = 4,

    /// <summary>Host 注入上下文（MenuName / Manual.*）。</summary>
    HostInjected = 5,

    /// <summary>未被任何配置引用。</summary>
    Unreferenced = 6
}

/// <summary>参数目录用途查询条件。</summary>
public sealed record ParameterCatalogUsageQuery(
    string? Keyword = null,
    string? Status = null,
    string? Role = null);

/// <summary>参数被产出/消费的引用信息。</summary>
public sealed record ParameterUsageReferenceDto(
    string SourceType,
    string SourceKey,
    string Detail,
    string? Status = null);

/// <summary>参数被测试项/绑定额外需求要求的记录。</summary>
public sealed record ParameterRequirementReferenceDto(
    string TestItemId,
    string GroupKey,
    string MissingPolicy,
    bool IsRequired,
    object? DefaultValue,
    bool IsSealed,
    bool IsEligibleAsCondition,
    string? SourcePreference);

/// <summary>单个参数定义的用途角色与引用汇总。</summary>
public sealed record ParameterCatalogEntryUsageDto(
    string ParamName,
    ParamValueType ValueType,
    string? Unit,
    int? Precision,
    string DisplayName,
    string? Description,
    ParamDefinitionStatus Status,
    IReadOnlyList<ParameterUsageRole> Roles,
    IReadOnlyList<ParameterUsageReferenceDto> ProducedBy,
    IReadOnlyList<ParameterUsageReferenceDto> ConsumedBy,
    IReadOnlyList<ParameterRequirementReferenceDto> RequiredBy);

/// <summary>参数目录用途视图结果。</summary>
public sealed record ParameterCatalogUsageDto(
    IReadOnlyList<ParameterCatalogEntryUsageDto> Items,
    int TotalCount);
