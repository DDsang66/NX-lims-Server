using OdmNx.Host.Domain.Enums;

namespace OdmNx.Host.Application.Contracts;

/// <summary>规则集发布快照 DTO。</summary>
public sealed record RuleSetPublicationDto(
    Guid Id,
    string Reference,
    RuleSetScopeType ScopeType,
    string ScopeKey,
    string Version,
    string SchemaVersion,
    string ContentHash,
    RuleSetPublicationStatus Status,
    DateTime? PublishedAtUtc,
    string? PublishedBy,
    DateTime? ActivatedAtUtc,
    string? ActivatedBy,
    DateTime CreatedAtUtc,
    DateTime? UpdatedAtUtc);

/// <summary>创建规则集发布草稿命令。</summary>
public sealed record CreateRuleSetPublicationCommand(
    RuleSetScopeType ScopeType,
    string? ScopeKey,
    string Version,
    string? SchemaVersion,
    string RuleSetJson);

/// <summary>更新规则集发布草稿内容命令。</summary>
public sealed record UpdateRuleSetPublicationContentCommand(Guid Id, string RuleSetJson);

/// <summary>规则集发布/启用/归档操作命令（可选操作人）。</summary>
public sealed record RuleSetPublicationActionCommand(Guid Id, string? Actor = null);

/// <summary>测试项-标准绑定 DTO。</summary>
public sealed record TestItemStandardBindingDto(
    Guid Id,
    string TestItemId,
    string? StandardId,
    string? StandardFamilyId,
    string? SupplementRuleSetRef,
    string? ProducerPreference,
    int? Priority,
    ScopeStatus Status,
    DateTime? EffectiveDateUtc,
    IReadOnlyList<TestItemParameterRequirementDto> ExtraParameterRequirements,
    DateTime CreatedAtUtc,
    DateTime? UpdatedAtUtc,
    IReadOnlyList<CapabilityBindingDto> CapabilityBindings);

/// <summary>创建测试项-标准绑定命令。</summary>
public sealed record CreateTestItemStandardBindingCommand(
    string TestItemId,
    string? StandardId,
    string? StandardFamilyId,
    string? SupplementRuleSetRef = null,
    string? ProducerPreference = null,
    int? Priority = null,
    ScopeStatus Status = ScopeStatus.Draft,
    DateTime? EffectiveDateUtc = null,
    IReadOnlyList<CapabilityBindingDto>? CapabilityBindings = null);

/// <summary>更新测试项-标准绑定命令。</summary>
public sealed record UpdateTestItemStandardBindingCommand(
    Guid Id,
    string? StandardId,
    string? StandardFamilyId,
    string? SupplementRuleSetRef,
    string? ProducerPreference,
    int? Priority,
    ScopeStatus Status,
    DateTime? EffectiveDateUtc,
    IReadOnlyList<CapabilityBindingDto>? CapabilityBindings = null);

/// <summary>设置绑定额外参数需求命令。</summary>
public sealed record SetBindingRequirementCommand(
    Guid BindingId,
    string ParamName,
    bool IsRequired,
    RequirementMissingPolicy MissingPolicy,
    object? DefaultValue = null,
    string? SourcePreference = null,
    bool IsSealed = false,
    IReadOnlyList<ParameterSourceKind>? SourcePrecedence = null,
    bool IsEligibleAsCondition = true);

/// <summary>需求策略 DTO。</summary>
public sealed record RequirementPolicyDto(
    Guid Id,
    string PolicyKey,
    RuleSetScopeType ScopeType,
    string ScopeKey,
    Guid RuleSetPublicationId,
    bool IsEnabled,
    ScopeStatus Status,
    DateTime CreatedAtUtc,
    DateTime? UpdatedAtUtc);

/// <summary>创建需求策略命令。</summary>
public sealed record CreateRequirementPolicyCommand(
    string PolicyKey,
    RuleSetScopeType ScopeType,
    string? ScopeKey,
    Guid RuleSetPublicationId,
    bool IsEnabled = true);

/// <summary>更新需求策略命令。</summary>
public sealed record UpdateRequirementPolicyCommand(Guid Id, Guid RuleSetPublicationId, bool IsEnabled);

/// <summary>适用性策略 DTO。</summary>
public sealed record ApplicabilityPolicyDto(
    Guid Id,
    string PolicyKey,
    RuleSetScopeType ScopeType,
    string ScopeKey,
    ApplicabilityTargetType TargetType,
    string? TargetKey,
    string ConditionJson,
    ApplicabilityOutcome Outcome,
    string ReasonCode,
    string? ReasonText,
    string Version,
    ScopeStatus Status,
    DateTime CreatedAtUtc,
    DateTime? UpdatedAtUtc);

/// <summary>创建适用性策略命令。</summary>
public sealed record CreateApplicabilityPolicyCommand(
    string PolicyKey,
    RuleSetScopeType ScopeType,
    string? ScopeKey,
    ApplicabilityTargetType TargetType,
    string? TargetKey,
    string ConditionJson,
    ApplicabilityOutcome Outcome,
    string ReasonCode,
    string? ReasonText = null,
    string? Version = null);

/// <summary>更新适用性策略命令。</summary>
public sealed record UpdateApplicabilityPolicyCommand(
    Guid Id,
    ApplicabilityTargetType TargetType,
    string? TargetKey,
    string ConditionJson,
    ApplicabilityOutcome Outcome,
    string ReasonCode,
    string? ReasonText);

/// <summary>通用状态变更命令（策略等）。</summary>
public sealed record ChangeStatusCommand(Guid Id, ScopeStatus Status);
