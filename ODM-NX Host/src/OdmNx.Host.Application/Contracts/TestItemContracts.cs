using OdmNx.Host.Domain.Enums;

namespace OdmNx.Host.Application.Contracts;

/// <summary>
/// 测试项需求项传输模型。
/// </summary>
public sealed record TestItemParameterRequirementDto(
    string ParamName,
    bool IsRequired,
    RequirementMissingPolicy MissingPolicy,
    object? DefaultValue,
    string? SourcePreference,
    bool IsSealed,
    IReadOnlyList<ParameterSourceKind> SourcePrecedence,
    bool IsEligibleAsCondition);

/// <summary>
/// 测试项需求组传输模型。
/// </summary>
public sealed record RequirementGroupDto(
    string GroupKey,
    string? DisplayName,
    RequirementGroupRole Role,
    string? ActivationConditionJson,
    IReadOnlyList<TestItemParameterRequirementDto> Requirements,
    IReadOnlyList<string> RequiredCapabilities);

/// <summary>
/// 测试项聚合传输模型。
/// </summary>
public sealed record TestItemDto(
    string TestItemId,
    string NameEn,
    string NameChn,
    string? Description,
    TestGroup Group,
    bool IsFeasible,
    TestItemStatus Status,
    IReadOnlyList<RequirementGroupDto> RequirementGroups,
    DateTime CreatedAtUtc,
    DateTime? UpdatedAtUtc);

/// <summary>创建测试项命令。</summary>
public sealed record CreateTestItemCommand(
    string TestItemId,
    string NameEn,
    string NameChn,
    string? Description,
    TestGroup Group,
    bool IsFeasible = true,
    TestItemStatus Status = TestItemStatus.Draft);

/// <summary>更新测试项基本信息命令。</summary>
public sealed record UpdateTestItemCommand(
    string TestItemId,
    string NameEn,
    string NameChn,
    string? Description,
    TestGroup Group,
    bool IsFeasible);

/// <summary>添加需求组命令。</summary>
public sealed record AddRequirementGroupCommand(
    string TestItemId,
    string GroupKey,
    string? DisplayName = null,
    RequirementGroupRole Role = RequirementGroupRole.Result,
    string? ActivationConditionJson = null,
    IReadOnlyList<string>? RequiredCapabilities = null);

/// <summary>更新需求组元数据命令。</summary>
public sealed record UpdateRequirementGroupCommand(
    string TestItemId,
    string GroupKey,
    string? DisplayName,
    RequirementGroupRole Role,
    string? ActivationConditionJson,
    IReadOnlyList<string>? RequiredCapabilities = null);

/// <summary>新增或更新需求组内参数需求命令（按 ParamName 判断新增/更新）。</summary>
public sealed record SetTestItemRequirementCommand(
    string TestItemId,
    string GroupKey,
    string ParamName,
    bool IsRequired,
    RequirementMissingPolicy MissingPolicy,
    object? DefaultValue = null,
    string? SourcePreference = null,
    bool IsSealed = false,
    IReadOnlyList<ParameterSourceKind>? SourcePrecedence = null,
    bool IsEligibleAsCondition = true);
