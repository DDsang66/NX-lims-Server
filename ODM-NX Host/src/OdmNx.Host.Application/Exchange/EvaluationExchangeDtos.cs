using OdmNx.Host.Application.Contracts;
using OdmNx.Host.Domain.Enums;

namespace OdmNx.Host.Application.Exchange;

/// <summary>Host 对外中性交换协议版本常量。</summary>
public static class HostEvaluationExchangeContract
{
    /// <summary>当前外部交换协议版本。</summary>
    public const string CurrentVersion = "1.0";
}

/// <summary>外部交换请求 v1（信封内仅 contractVersion + 字段）。</summary>
public sealed record EvaluationExchangeRequestV1
{
    /// <summary>协议版本，当前必须为 1.0。</summary>
    public string ContractVersion { get; init; } = HostEvaluationExchangeContract.CurrentVersion;

    /// <summary>测试项业务标识。</summary>
    public string TestItemId { get; init; } = string.Empty;

    /// <summary>本次选择的标准集合。</summary>
    public IReadOnlyList<string> StandardIds { get; init; } = Array.Empty<string>();

    /// <summary>可选买家标识。</summary>
    public string? BuyerId { get; init; }

    /// <summary>外部/人工显式套餐选择。</summary>
    public IReadOnlyList<EvaluationExchangePackageSelectionInputV1> PackageSelections { get; init; } =
        Array.Empty<EvaluationExchangePackageSelectionInputV1>();

    /// <summary>运行期输入参数。</summary>
    public IReadOnlyDictionary<string, object?> Inputs { get; init; } =
        new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);

    /// <summary>外部/订单显式指定的能力提供者。</summary>
    public IReadOnlyList<EvaluationExchangeCapabilitySelectionInputV1> CapabilitySelections { get; init; } =
        Array.Empty<EvaluationExchangeCapabilitySelectionInputV1>();

    /// <summary>适用性强制覆盖指令。</summary>
    public IReadOnlyList<EvaluationExchangeApplicabilityOverrideDirectiveV1> ApplicabilityOverrides { get; init; } =
        Array.Empty<EvaluationExchangeApplicabilityOverrideDirectiveV1>();

    /// <summary>Core Trace 级别（None / Rules）。</summary>
    public string TraceLevel { get; init; } = "Rules";

    /// <summary>不透明外部关联号。</summary>
    public string? ExternalReference { get; init; }
}

/// <summary>外部交换套餐选择输入。</summary>
public sealed record EvaluationExchangePackageSelectionInputV1(
    string PackageId,
    string? LineId = null);

/// <summary>外部交换能力槽位提供者选择输入。</summary>
public sealed record EvaluationExchangeCapabilitySelectionInputV1(
    string Capability,
    string ProviderReference);

/// <summary>外部交换适用性强制覆盖指令。</summary>
public sealed record EvaluationExchangeApplicabilityOverrideDirectiveV1(
    ApplicabilityTargetType TargetType,
    string? TargetKey = null,
    bool ForceApplicable = true,
    string? ReasonCode = null,
    string? ReasonText = null,
    string? AuthorizationReference = null,
    bool IsAuthorized = false);

/// <summary>成功响应信封 v1。</summary>
public sealed record EvaluationExchangeSuccessResponseV1
{
    /// <summary>协议版本。</summary>
    public string ContractVersion { get; init; } = HostEvaluationExchangeContract.CurrentVersion;

    /// <summary>固定为 true。</summary>
    public bool Success { get; init; } = true;

    /// <summary>中性运行结果投影。</summary>
    public EvaluationExchangeResultV1 Data { get; init; } = new();
}

/// <summary>失败响应信封 v1。</summary>
public sealed record EvaluationExchangeErrorResponseV1
{
    /// <summary>协议版本。</summary>
    public string ContractVersion { get; init; } = HostEvaluationExchangeContract.CurrentVersion;

    /// <summary>固定为 false。</summary>
    public bool Success { get; init; }

    /// <summary>结构化错误。</summary>
    public EvaluationExchangeErrorV1 Error { get; init; } = new(string.Empty, string.Empty, Array.Empty<string>());
}

/// <summary>外部交换错误体 v1。</summary>
public sealed record EvaluationExchangeErrorV1(
    string Code,
    string Message,
    IReadOnlyList<string> Details);

/// <summary>外部交换运行结果投影 v1。</summary>
public sealed record EvaluationExchangeResultV1
{
    public Guid RunId { get; init; }
    public EvaluationOutcome Outcome { get; init; }
    public string TestItemId { get; init; } = string.Empty;
    public IReadOnlyList<string> StandardIds { get; init; } = Array.Empty<string>();
    public string? BuyerId { get; init; }
    public IReadOnlyList<EvaluationExchangePackageSelectionDecisionV1> PackageSelections { get; init; } =
        Array.Empty<EvaluationExchangePackageSelectionDecisionV1>();
    public IReadOnlyList<EvaluationExchangeApplicabilityDecisionV1> ApplicabilityDecisions { get; init; } =
        Array.Empty<EvaluationExchangeApplicabilityDecisionV1>();
    public EvaluationExchangePlanSnapshotV1? Plan { get; init; }
    public EvaluationExchangeValidationResultV1 Validation { get; init; } = new();
    public IReadOnlyDictionary<string, object?> Parameters { get; init; } =
        new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
    public IReadOnlyList<EvaluationExchangeParameterResolutionV1> ParameterResolutions { get; init; } =
        Array.Empty<EvaluationExchangeParameterResolutionV1>();
    public IReadOnlyList<EvaluationExchangeLayerExecutionTraceV1> LayerExecutions { get; init; } =
        Array.Empty<EvaluationExchangeLayerExecutionTraceV1>();
    public IReadOnlyList<EvaluationExchangeDiagnosticV1> Diagnostics { get; init; } =
        Array.Empty<EvaluationExchangeDiagnosticV1>();
    public string? ExternalReference { get; init; }
    public DateTime EvaluatedAtUtc { get; init; }
}

public sealed record EvaluationExchangePackageSelectionDecisionV1(
    string PackageId,
    string? PackageVersion,
    string? PackageLineId,
    string? MenuName,
    string? RuleSetRef,
    int? Priority,
    bool IsDefault,
    string SelectedBy,
    string? TestItemId);

public sealed record EvaluationExchangeApplicabilityDecisionV1(
    ApplicabilityTargetType TargetType,
    string? TargetKey,
    ApplicabilityDecisionOutcome Outcome,
    string ReasonCode,
    string? ReasonText,
    RuleSetScopeType? SourceScopeType,
    string? SourceScopeKey,
    string? PolicyKey,
    string? PolicyVersion,
    EvaluationExchangeApplicabilityDecisionV1? OverriddenDecision = null,
    string? OverrideReasonCode = null,
    string? OverrideReasonText = null,
    string? AuthorizationReference = null,
    string? AuthorizedBy = null,
    string? AuthorizationMethod = null,
    DateTime? AuthorizedAtUtc = null);

public sealed record EvaluationExchangeDiagnosticV1(
    string Code,
    string Message,
    string? Target = null);

public sealed record EvaluationExchangePlanSnapshotV1
{
    public IReadOnlyList<EvaluationExchangePlanLayerV1> Layers { get; init; } =
        Array.Empty<EvaluationExchangePlanLayerV1>();
    public IReadOnlyList<EvaluationExchangeEffectiveRequirementV1> Requirements { get; init; } =
        Array.Empty<EvaluationExchangeEffectiveRequirementV1>();
    public IReadOnlyList<EvaluationExchangeDiagnosticV1> Diagnostics { get; init; } =
        Array.Empty<EvaluationExchangeDiagnosticV1>();
    public IReadOnlyList<EvaluationExchangeCapabilityProviderDecisionV1> CapabilityProviderDecisions { get; init; } =
        Array.Empty<EvaluationExchangeCapabilityProviderDecisionV1>();
    public IReadOnlyList<string> HiddenConditionParameters { get; init; } = Array.Empty<string>();
}

public sealed record EvaluationExchangePlanLayerV1
{
    public string LayerKey { get; init; } = string.Empty;
    public RuleSetScopeType ScopeType { get; init; }
    public string ScopeKey { get; init; } = string.Empty;
    public string RuleSetReference { get; init; } = string.Empty;
    public int Stage { get; init; }
    public bool IsControlLayer { get; init; }
    public IReadOnlyList<string> Dependencies { get; init; } = Array.Empty<string>();
    public IReadOnlyList<string> ProvidedParameters { get; init; } = Array.Empty<string>();
    public IReadOnlyList<string> RequiredInputs { get; init; } = Array.Empty<string>();
    public string? PackageId { get; init; }
    public string? PackageLineId { get; init; }
    public int Order { get; init; }
    public int SourcePriority { get; init; }
    public ParameterSourceKind SourceKind { get; init; }
    public IReadOnlyList<string> SealedParameters { get; init; } = Array.Empty<string>();
    public IReadOnlyList<string> HiddenConditionParameters { get; init; } = Array.Empty<string>();
}

public sealed record EvaluationExchangeEffectiveRequirementV1(
    string GroupKey,
    string? GroupDisplayName,
    RequirementGroupRole Role,
    string ParamName,
    bool IsRequired,
    RequirementMissingPolicy MissingPolicy,
    object? DefaultValue,
    string? SourcePreference,
    bool IsNotApplicable,
    bool IsSealed,
    IReadOnlyList<ParameterSourceKind>? SourcePrecedence,
    bool IsEligibleAsCondition);

public sealed record EvaluationExchangeCapabilityProviderDecisionV1(
    string Capability,
    string? SelectedProviderReference,
    CapabilityProviderKind? SelectedKind,
    string? SelectedScopeKey,
    string? RuleSetReference,
    string SelectionSource,
    IReadOnlyList<EvaluationExchangeCapabilityProviderCandidateDecisionV1> Candidates);

public sealed record EvaluationExchangeCapabilityProviderCandidateDecisionV1(
    string ProviderReference,
    CapabilityProviderKind Kind,
    string ScopeKey,
    ScopeStatus Status,
    string? RuleSetReference,
    bool Eligible,
    string? RejectionReason);

public sealed record EvaluationExchangeValidationResultV1
{
    public ValidationStatus Status { get; init; }
    public bool RequiresManualReview { get; init; }
    public IReadOnlyList<EvaluationExchangeRequirementValidationItemV1> Items { get; init; } =
        Array.Empty<EvaluationExchangeRequirementValidationItemV1>();
    public IReadOnlyList<EvaluationExchangeParameterValidationItemV1> ParameterValidations { get; init; } =
        Array.Empty<EvaluationExchangeParameterValidationItemV1>();
    public IReadOnlyList<EvaluationExchangeParameterSourceConflictV1> SourceConflicts { get; init; } =
        Array.Empty<EvaluationExchangeParameterSourceConflictV1>();
}

public sealed record EvaluationExchangeRequirementValidationItemV1(
    string GroupKey,
    string ParamName,
    RequirementMissingPolicy MissingPolicy,
    bool IsRequired,
    RequirementValidationStatus Status,
    RequirementMissingReason MissingReason,
    RequirementValueSource Source,
    object? Value,
    string? SourceLayerKey,
    string? RuleSetReference,
    bool RequiresManualReview,
    string? Message);

public sealed record EvaluationExchangeParameterValidationItemV1(
    string ParamName,
    ParameterValidationStatus Status,
    object? Value,
    ParamValueType? ExpectedType,
    string? ActualType,
    IReadOnlyList<object?>? ExpectedAllowedValues,
    int? ExpectedPrecision,
    string? SourceLayerKey,
    string? RuleSetReference,
    bool RequiresManualReview,
    string? ReasonCode,
    string? Message);

public sealed record EvaluationExchangeParameterSourceConflictV1(
    string ParamName,
    string? SelectedSourceLayerKey,
    object? SelectedValue,
    string? ConflictingSourceLayerKey,
    string? ConflictingRuleSetReference,
    object? ConflictingValue,
    string ReasonCode,
    string Message);

public sealed record EvaluationExchangeParameterResolutionV1(
    string ParamName,
    object? Value,
    string? SourceLayerKey,
    RuleSetScopeType? ScopeType,
    string? ScopeKey,
    string? RuleSetReference,
    bool IsSealed,
    bool IsSelected,
    string? RejectionReason,
    int? SourcePriority,
    bool IsEligibleAsCondition);

public sealed record EvaluationExchangeLayerExecutionTraceV1(
    string LayerKey,
    RuleSetScopeType ScopeType,
    string ScopeKey,
    string RuleSetReference,
    IReadOnlyList<string> AssignedParameters,
    IReadOnlyList<EvaluationExchangeRuleMatchTraceV1> RuleTraces);

public sealed record EvaluationExchangeRuleMatchTraceV1(
    string RuleId,
    string ParamName,
    int Priority,
    string ConditionResult,
    bool Matched,
    IReadOnlyList<string> AssignedParameters,
    IReadOnlyList<string> Warnings,
    string ReasonCode,
    string? Reason);
