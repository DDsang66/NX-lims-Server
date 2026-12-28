using System.Text.Json.Serialization;
using OdmNx.Host.Domain.Enums;
using OdmNx.ParamEngine.Core.Evaluation;

namespace OdmNx.Host.Application.Contracts;

/// <summary>一次求值运行的中性结论。</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum EvaluationOutcome
{
    /// <summary>全部适用并正常执行完成。</summary>
    Completed = 1,

    /// <summary>存在被授权覆盖强制适用的 N/A 作用域并完成执行。</summary>
    ForcedCompleted = 2,

    /// <summary>部分标准/作用域不适用，其余作用域正常执行。</summary>
    PartiallyNotApplicable = 3,

    /// <summary>整体不适用，未进入需求展开与规则执行。</summary>
    NotApplicable = 4
}

/// <summary>适用性决策最终结论（含被覆盖后的强制适用）。</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ApplicabilityDecisionOutcome
{
    /// <summary>适用。</summary>
    Applicable = 1,

    /// <summary>不适用（N/A）。</summary>
    NotApplicable = 2,

    /// <summary>原判定为 N/A，但被已授权运行期指令强制适用。</summary>
    ForcedApplicable = 3
}

/// <summary>运行时诊断稳定码。</summary>
public static class HostRuntimeDiagnosticCodes
{
    /// <summary>需求组激活条件因输入缺失/类型不匹配求值为 Unknown，按未激活处理。</summary>
    public const string RequirementGroupActivationUnknown = "REQUIREMENT_GROUP_ACTIVATION_UNKNOWN";

    /// <summary>需求组激活条件 JSON 无法解析，按未激活处理。</summary>
    public const string RequirementGroupConditionInvalid = "REQUIREMENT_GROUP_CONDITION_INVALID";

    /// <summary>适用性策略条件求值为 Unknown，未触发策略。</summary>
    public const string ApplicabilityConditionUnknown = "APPLICABILITY_CONDITION_UNKNOWN";

    /// <summary>运行期强制适用指令未授权，已忽略。</summary>
    public const string ApplicabilityOverrideUnauthorized = "APPLICABILITY_OVERRIDE_UNAUTHORIZED";

    /// <summary>运行期强制适用指令已授权，但没有匹配的 N/A 决策，未改变结果。</summary>
    public const string ApplicabilityOverrideNoEffect = "APPLICABILITY_OVERRIDE_NO_EFFECT";

    /// <summary>强制适用指令缺少必要目标键。</summary>
    public const string ApplicabilityOverrideTargetInvalid = "APPLICABILITY_OVERRIDE_TARGET_INVALID";

    /// <summary>套餐选择按显式/默认策略完成。</summary>
    public const string PackageSelectionResolved = "PACKAGE_SELECTION_RESOLVED";
}

/// <summary>
/// 中性求值请求：不绑定 CheckListItem / Order / TestPoint 等外部业务单据。
/// </summary>
public sealed record EvaluationRequest
{
    /// <summary>测试项业务标识。</summary>
    public string TestItemId { get; init; } = string.Empty;

    /// <summary>本次选择的标准集合（可空；忽略顺序与大小写重复）。</summary>
    public IReadOnlyList<string> StandardIds { get; init; } = Array.Empty<string>();

    /// <summary>可选买家标识，用于套餐选择与买家 manual 配置作用域。</summary>
    public string? BuyerId { get; init; }

    /// <summary>外部/人工显式指定的套餐或套餐行选择（中性标识）。</summary>
    public IReadOnlyList<PackageSelectionInput> PackageSelections { get; init; } =
        Array.Empty<PackageSelectionInput>();

    /// <summary>运行期输入参数（操作员/样品/设备/订单输入）。</summary>
    public IReadOnlyDictionary<string, object?> Inputs { get; init; } =
        new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);

    /// <summary>外部/订单显式指定的能力槽位提供者（如 PreWashProcedure → Standard:ISO-6330）。</summary>
    public IReadOnlyList<CapabilitySelectionInput> CapabilitySelections { get; init; } =
        Array.Empty<CapabilitySelectionInput>();

    /// <summary>中性运行期适用性覆盖指令（如订单强制测试）。</summary>
    public IReadOnlyList<ApplicabilityOverrideDirective> ApplicabilityOverrides { get; init; } =
        Array.Empty<ApplicabilityOverrideDirective>();

    /// <summary>传递给 Core 的规则级 Trace 级别。</summary>
    public EvaluationTraceLevel TraceLevel { get; init; } = EvaluationTraceLevel.Rules;

    /// <summary>不透明外部关联号，仅用于审计/关联，Host 不解析。</summary>
    public string? ExternalReference { get; init; }
}

/// <summary>中性套餐选择输入：指定套餐标识与可选套餐行标识。</summary>
public sealed record PackageSelectionInput(
    string PackageId,
    string? LineId = null);

/// <summary>中性能力槽位提供者选择输入：能力名 → 提供者引用（Standard:... / StandardFamily:... / ProcedureProfile:...）。</summary>
public sealed record CapabilitySelectionInput(
    string Capability,
    string ProviderReference);

/// <summary>
/// 中性运行期适用性覆盖指令。
/// <paramref name="IsAuthorized"/> 由外层/授权端口确认后传入；未授权指令会被忽略并记录诊断。
/// </summary>
public sealed record ApplicabilityOverrideDirective(
    ApplicabilityTargetType TargetType,
    string? TargetKey,
    bool ForceApplicable = true,
    string? ReasonCode = null,
    string? ReasonText = null,
    string? AuthorizationReference = null,
    bool IsAuthorized = false);

/// <summary>套餐选择决策记录（配置态来源 + 选择策略）。</summary>
public sealed record PackageSelectionDecision(
    string PackageId,
    string? PackageVersion,
    string? PackageLineId,
    string? MenuName,
    string? RuleSetRef,
    int? Priority,
    bool IsDefault,
    string SelectedBy,
    string? TestItemId);

/// <summary>套餐选择解析结果。</summary>
public sealed record PackageSelectionResolution(
    IReadOnlyList<PackageSelectionDecision> Decisions,
    IReadOnlyList<EvaluationDiagnostic> Diagnostics);

/// <summary>适用性决策记录；强制适用时保留原始 N/A 决策在 <see cref="OverriddenDecision"/> 中。</summary>
public sealed record ApplicabilityDecision(
    ApplicabilityTargetType TargetType,
    string? TargetKey,
    ApplicabilityDecisionOutcome Outcome,
    string ReasonCode,
    string? ReasonText,
    RuleSetScopeType? SourceScopeType,
    string? SourceScopeKey,
    string? PolicyKey,
    string? PolicyVersion,
    ApplicabilityDecision? OverriddenDecision = null,
    string? OverrideReasonCode = null,
    string? OverrideReasonText = null,
    string? AuthorizationReference = null,
    string? AuthorizedBy = null,
    string? AuthorizationMethod = null,
    DateTime? AuthorizedAtUtc = null);

/// <summary>适用性解析结果：全部决策 + 总体结论 + 诊断。</summary>
public sealed record ApplicabilityResolution(
    IReadOnlyList<ApplicabilityDecision> Decisions,
    EvaluationOutcome Outcome,
    IReadOnlyList<EvaluationDiagnostic> Diagnostics);

/// <summary>中性运行时诊断信息。</summary>
public sealed record EvaluationDiagnostic(
    string Code,
    string Message,
    string? Target = null);

/// <summary>最终验证总体状态。</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ValidationStatus
{
    /// <summary>全部需求满足，无需人工裁定。</summary>
    Valid = 1,

    /// <summary>存在缺失/兜底/冲突项，需要人工裁定。</summary>
    NeedsManualReview = 2,

    /// <summary>保留给后续参数约束校验的非法状态。</summary>
    Invalid = 3
}

/// <summary>单个需求项在分层执行后的验收状态。</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum RequirementValidationStatus
{
    /// <summary>由运行期外部输入满足。</summary>
    SatisfiedByInput = 1,

    /// <summary>由规则层产出满足。</summary>
    SatisfiedByRule = 2,

    /// <summary>由匹配的绑定补充规则层产出满足。</summary>
    SatisfiedBySupplementRule = 3,

    /// <summary>按 UseDefault 正常补默认值。</summary>
    FilledByDefault = 4,

    /// <summary>因规则计算失败而用默认值兜底，需人工裁定。</summary>
    FallbackDefaultApplied = 5,

    /// <summary>必填需求缺失。</summary>
    MissingRequired = 6,

    /// <summary>FailValidation 策略下缺失，需人工裁定。</summary>
    FailedValidation = 7,

    /// <summary>参数级 N/A 终态。</summary>
    NotApplicable = 8,

    /// <summary>多个补充规则层产出同名参数且值冲突。</summary>
    SupplementConflict = 9,

    /// <summary>可选需求未产出。</summary>
    OptionalNotProduced = 10
}

/// <summary>需求缺失或未满足的细分原因。</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum RequirementMissingReason
{
    /// <summary>无缺失/无异常。</summary>
    None = 0,

    /// <summary>需要外部输入但未提供。</summary>
    InputNotProvided = 1,

    /// <summary>没有规则产出该参数（正常未命中/未产出）。</summary>
    NoRuleProduced = 2,

    /// <summary>规则执行异常被跳过。</summary>
    RuleExecutionFailed = 3,

    /// <summary>规则条件求值为 Unknown。</summary>
    ConditionUnknown = 4,

    /// <summary>规则命中但必填赋值因缺失值被跳过。</summary>
    RequiredAssignmentSkipped = 5,

    /// <summary>没有匹配的绑定或补充规则集。</summary>
    SupplementBindingMissing = 6,

    /// <summary>补充规则层未出现在本次计划中。</summary>
    SupplementLayerNotInPlan = 7,

    /// <summary>补充规则层已执行但未产出目标参数。</summary>
    SupplementLayerNotMatched = 8,

    /// <summary>补充规则执行失败。</summary>
    SupplementLayerFailed = 9,

    /// <summary>补充规则条件求值 Unknown。</summary>
    SupplementConditionUnknown = 10,

    /// <summary>补充规则已产出，但最终来源被其他层覆盖。</summary>
    SupplementProducedButOverridden = 11,

    /// <summary>SourcePreference 指定的补充来源不存在。</summary>
    SupplementPreferenceNotFound = 12,

    /// <summary>多个补充规则层对同一参数给出不同值。</summary>
    SupplementConflict = 13,

    /// <summary>UseDefault 正常补默认值。</summary>
    DefaultApplied = 14,

    /// <summary>参数级 N/A 终态。</summary>
    NotApplicable = 15
}

/// <summary>需求最终值的来源类别。</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum RequirementValueSource
{
    /// <summary>无值。</summary>
    None = 0,

    /// <summary>外部请求输入。</summary>
    Input = 1,

    /// <summary>规则层输出。</summary>
    Rule = 2,

    /// <summary>绑定补充规则层输出。</summary>
    SupplementRule = 3,

    /// <summary>需求默认值。</summary>
    Default = 4,

    /// <summary>参数级 N/A。</summary>
    NotApplicable = 5
}

/// <summary>
/// 单个 EffectiveRequirement 在分层执行后的验收记录。
/// 与运行期观察信息 <see cref="EvaluationDiagnostic"/> 分离。
/// </summary>
public sealed record RequirementValidationItem(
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

/// <summary>最终需求验收汇总：需求满足性（P8-01）、参数定义约束校验（P8-02）与来源冲突（P8-03）。</summary>
public sealed record EvaluationValidationResult(
    ValidationStatus Status,
    bool RequiresManualReview,
    IReadOnlyList<RequirementValidationItem> Items,
    IReadOnlyList<ParameterValidationItem> ParameterValidations)
{
    /// <summary>参数来源优先级 / Sealed 裁决冲突记录。</summary>
    public IReadOnlyList<ParameterSourceConflict> SourceConflicts { get; init; } =
        Array.Empty<ParameterSourceConflict>();

    /// <summary>无需求项/参数项时的有效空结果。</summary>
    public static EvaluationValidationResult EmptyValid { get; } = new(
        ValidationStatus.Valid,
        false,
        Array.Empty<RequirementValidationItem>(),
        Array.Empty<ParameterValidationItem>());
}

/// <summary>单个参数来源裁决冲突（sealed 冲突 / 同级来源冲突 / sealed 与 Input 冲突）。</summary>
public sealed record ParameterSourceConflict(
    string ParamName,
    string? SelectedSourceLayerKey,
    object? SelectedValue,
    string? ConflictingSourceLayerKey,
    string? ConflictingRuleSetReference,
    object? ConflictingValue,
    string ReasonCode,
    string Message);

/// <summary>参数来源裁决稳定原因码。</summary>
public static class HostParameterSourceConflictCodes
{
    /// <summary>Sealed 候选与请求输入值不同。</summary>
    public const string SealedInputConflict = "PARAM_SOURCE_SEALED_INPUT_CONFLICT";

    /// <summary>同优先级多个来源写入不同值。</summary>
    public const string SamePriorityConflict = "PARAM_SOURCE_SAME_PRIORITY_CONFLICT";

    /// <summary>同优先级多个 sealed 来源写入不同值。</summary>
    public const string SealedSamePriorityConflict = "PARAM_SOURCE_SEALED_SAME_PRIORITY_CONFLICT";
}

/// <summary>参数条件可见性稳定码（P8-05）。</summary>
public static class HostConditionVisibilityCodes
{
    /// <summary>层依赖的输入参数被声明为不可回流条件。</summary>
    public const string NotEligibleAsCondition = "CONDITION_NOT_ELIGIBLE";
}

/// <summary>单个最终生成参数按 ParamDefinition 校验的状态。</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ParameterValidationStatus
{
    /// <summary>符合参数定义。</summary>
    Valid = 1,

    /// <summary>参数目录中不存在该参数定义。</summary>
    DefinitionNotFound = 2,

    /// <summary>参数定义存在但未处于 Active 状态。</summary>
    DefinitionInactive = 3,

    /// <summary>值类型与 ParamDefinition.ValueType 不兼容。</summary>
    TypeMismatch = 4,

    /// <summary>值不在 AllowedValues 中。</summary>
    AllowedValueViolation = 5,

    /// <summary>Number 小数位数超过 Precision。</summary>
    PrecisionExceeded = 6
}

/// <summary>参数定义校验结果的稳定原因码。</summary>
public static class HostParameterValidationReasonCodes
{
    /// <summary>缺失参数定义。</summary>
    public const string DefinitionNotFound = "PARAM_DEFINITION_NOT_FOUND";

    /// <summary>参数定义未激活。</summary>
    public const string DefinitionInactive = "PARAM_DEFINITION_INACTIVE";

    /// <summary>类型不兼容。</summary>
    public const string TypeMismatch = "PARAM_TYPE_MISMATCH";

    /// <summary>允许值不匹配。</summary>
    public const string AllowedValueViolation = "PARAM_ALLOWED_VALUE_VIOLATION";

    /// <summary>精度超限。</summary>
    public const string PrecisionExceeded = "PARAM_PRECISION_EXCEEDED";
}

/// <summary>单个最终生成参数的 ParamDefinition 约束校验记录。</summary>
public sealed record ParameterValidationItem(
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

/// <summary>有效参数需求（需求组激活 + 匹配绑定额外需求展开后）。</summary>
public sealed record EffectiveRequirement(
    string GroupKey,
    string? GroupDisplayName,
    RequirementGroupRole Role,
    string ParamName,
    bool IsRequired,
    RequirementMissingPolicy MissingPolicy,
    object? DefaultValue,
    string? SourcePreference,
    bool IsNotApplicable = false,
    bool IsSealed = false,
    IReadOnlyList<ParameterSourceKind>? SourcePrecedence = null,
    bool IsEligibleAsCondition = true);

/// <summary>
/// 求值计划层：按拓扑顺序执行的规则集快照作用域层。
/// </summary>
public sealed record EvaluationPlanLayer(
    string LayerKey,
    RuleSetScopeType ScopeType,
    string ScopeKey,
    string RuleSetReference,
    int Stage,
    bool IsControlLayer,
    IReadOnlyList<string> Dependencies,
    IReadOnlyList<string> ProvidedParameters,
    IReadOnlyList<string> RequiredInputs,
    string? PackageId = null,
    string? PackageLineId = null,
    int Order = 0)
{
    /// <summary>来源优先级（越大越优先；独立于 DAG 执行 Stage）。</summary>
    public int SourcePriority { get; init; }

    /// <summary>来源类别（用于需求级 SourcePrecedence 映射）。</summary>
    public ParameterSourceKind SourceKind { get; init; } = ParameterSourceKind.StandardRule;

    /// <summary>该层声明为 sealed 的参数集合。</summary>
    public IReadOnlyList<string> SealedParameters { get; init; } = Array.Empty<string>();

    /// <summary>该层声明不可回流到后续规则条件的参数集合（P8-05）。</summary>
    public IReadOnlyList<string> HiddenConditionParameters { get; init; } = Array.Empty<string>();
}

/// <summary>运行时基础来源优先级（越大越优先；后续可按需求配置覆盖）。</summary>
public static class HostParameterSourcePriorities
{
    /// <summary>请求/订单输入。</summary>
    public const int RequestInput = 1000;

    /// <summary>控制策略层。</summary>
    public const int ControlRule = 900;

    /// <summary>买家 manual 覆盖层。</summary>
    public const int BuyerManualOverride = 800;

    /// <summary>套餐行规则层。</summary>
    public const int BuyerPackageRule = 700;

    /// <summary>绑定补充规则层。</summary>
    public const int SupplementRule = 400;

    /// <summary>标准/标准族/能力提供者规则层。</summary>
    public const int StandardRule = 500;

    /// <summary>需求默认值。</summary>
    public const int RequirementDefault = 100;
}

/// <summary>控制输出阶段解析结果：需求策略等控制层。</summary>
public sealed record ControlLayerResolution(
    IReadOnlyList<EvaluationPlanLayer> Layers,
    IReadOnlyList<EvaluationDiagnostic> Diagnostics);

/// <summary>求值计划快照：分层执行顺序 + 有效需求 + 诊断 + 能力提供者决策。</summary>
public sealed record EvaluationPlanSnapshot(
    IReadOnlyList<EvaluationPlanLayer> Layers,
    IReadOnlyList<EffectiveRequirement> Requirements,
    IReadOnlyList<EvaluationDiagnostic> Diagnostics)
{
    /// <summary>本次计划解析中的能力槽位提供者选择决策。</summary>
    public IReadOnlyList<CapabilityProviderDecision> CapabilityProviderDecisions { get; init; } =
        Array.Empty<CapabilityProviderDecision>();

    /// <summary>计划解析阶段确定的不可回流条件参数集合（P8-05）。</summary>
    public IReadOnlyList<string> HiddenConditionParameters { get; init; } =
        Array.Empty<string>();
}

/// <summary>参数结果来源记录（保留候选/覆盖链，便于审计与双跑对照）。</summary>
public sealed record ParameterResolution(
    string ParamName,
    object? Value,
    string? SourceLayerKey,
    RuleSetScopeType? ScopeType,
    string? ScopeKey,
    string? RuleSetReference,
    bool IsSealed = false,
    bool IsSelected = true,
    string? RejectionReason = null,
    int? SourcePriority = null,
    bool IsEligibleAsCondition = true);

/// <summary>单层规则执行摘要（含 Core 规则级 Trace）。</summary>
public sealed record LayerExecutionTrace(
    string LayerKey,
    RuleSetScopeType ScopeType,
    string ScopeKey,
    string RuleSetReference,
    IReadOnlyList<string> AssignedParameters,
    IReadOnlyList<RuleMatchTrace> RuleTraces);

/// <summary>中性求值运行结果。</summary>
public sealed record EvaluationRunResult(
    Guid RunId,
    EvaluationOutcome Outcome,
    string TestItemId,
    IReadOnlyList<string> StandardIds,
    string? BuyerId,
    IReadOnlyList<PackageSelectionDecision> PackageSelections,
    IReadOnlyList<ApplicabilityDecision> ApplicabilityDecisions,
    EvaluationPlanSnapshot? Plan,
    EvaluationValidationResult Validation,
    IReadOnlyDictionary<string, object?> Parameters,
    IReadOnlyList<ParameterResolution> ParameterResolutions,
    IReadOnlyList<LayerExecutionTrace> LayerExecutions,
    IReadOnlyList<EvaluationDiagnostic> Diagnostics,
    string? ExternalReference,
    DateTime EvaluatedAtUtc);
