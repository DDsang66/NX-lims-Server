using System.Text.Json.Serialization;
using OdmNx.Host.Domain.Enums;

namespace OdmNx.Host.Application.Contracts;

/// <summary>能力提供者作用域类型（来自仓储/配置的描述，不属于 Core 计算协议）。</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum CapabilityProviderKind
{
    /// <summary>标准作用域（Standard）。</summary>
    Standard = 1,

    /// <summary>标准族作用域（StandardFamily）。</summary>
    StandardFamily = 2,

    /// <summary>设备/程序配置作用域（ProcedureProfile）。</summary>
    ProcedureProfile = 3
}

/// <summary>能力提供者声明的参数贡献描述。</summary>
public sealed record CapabilityProviderParameterDescriptor(
    string ParamName,
    bool IsDefaultProducer,
    int? Priority,
    IReadOnlyList<string> RequiredInputs,
    bool IsSealed,
    bool IsEligibleAsCondition);

/// <summary>能力提供者目录项：描述某个可提供能力的 Standard / StandardFamily / ProcedureProfile 作用域。</summary>
public sealed record CapabilityProviderDescriptor(
    CapabilityProviderKind Kind,
    string ScopeKey,
    string Name,
    ScopeStatus Status,
    string? RuleSetReference,
    IReadOnlyList<string> ProvidedCapabilities,
    IReadOnlyList<CapabilityProviderParameterDescriptor> ProvidedParameters,
    int? SourcePriority = null)
{
    /// <summary>稳定提供者引用（如 Standard:ISO-6330 / ProcedureProfile:Miele）。</summary>
    public string ProviderReference => $"{Kind}:{ScopeKey}";
}

/// <summary>能力槽位到提供者作用域的配置绑定 DTO/输入。</summary>
public sealed record CapabilityBindingDto(string Capability, string ProviderReference);

/// <summary>能力提供者选择的稳定来源标识。</summary>
public static class HostCapabilitySelectionSources
{
    /// <summary>请求/订单显式指定。</summary>
    public const string ExplicitRequest = "ExplicitRequest";

    /// <summary>选中套餐行的显式绑定。</summary>
    public const string BuyerPackageLine = "BuyerPackageLine";

    /// <summary>买家 manual 控制策略输出。</summary>
    public const string BuyerManualControlOutput = "BuyerManualControlOutput";

    /// <summary>TestItemStandardBinding 默认偏好。</summary>
    public const string BindingDefault = "BindingDefault";

    /// <summary>唯一 Active 候选自动选中。</summary>
    public const string UniqueCandidate = "UniqueCandidate";
}

/// <summary>能力提供者控制输出保留键约定：CapabilityProvider.{Capability}。</summary>
public static class HostCapabilityControlOutputs
{
    /// <summary>控制输出键前缀。</summary>
    public const string ProviderPrefix = "CapabilityProvider.";

    /// <summary>构造指定能力槽位的控制输出键。</summary>
    public static string ProviderKey(string capability) => ProviderPrefix + capability;
}

/// <summary>能力提供者解析稳定错误/诊断码。</summary>
public static class HostCapabilityProviderCodes
{
    /// <summary>声明的必需能力没有任何 Active 提供者。</summary>
    public const string ProviderMissing = "CAPABILITY_PROVIDER_MISSING";

    /// <summary>显式指定的提供者引用不存在。</summary>
    public const string ProviderNotFound = "CAPABILITY_PROVIDER_NOT_FOUND";

    /// <summary>显式指定的提供者未处于 Active 状态。</summary>
    public const string ProviderInactive = "CAPABILITY_PROVIDER_INACTIVE";

    /// <summary>显式指定的提供者未声明该能力。</summary>
    public const string ProviderCapabilityMissing = "CAPABILITY_PROVIDER_CAPABILITY_MISSING";

    /// <summary>提供者作用域未配置规则集引用。</summary>
    public const string ProviderRuleSetMissing = "CAPABILITY_PROVIDER_RULESET_MISSING";

    /// <summary>提供者引用格式非法或指向不支持的作用域类型。</summary>
    public const string ProviderReferenceInvalid = "CAPABILITY_PROVIDER_REFERENCE_INVALID";

    /// <summary>多个同优先级提供者无法裁决。</summary>
    public const string ProviderConflict = "CAPABILITY_PROVIDER_CONFLICT";

    /// <summary>控制输出中的提供者引用值类型非法。</summary>
    public const string ProviderControlOutputInvalid = "CAPABILITY_PROVIDER_CONTROL_OUTPUT_INVALID";
}

/// <summary>单个候选提供者在本次解析中的评估记录。</summary>
public sealed record CapabilityProviderCandidateDecision(
    string ProviderReference,
    CapabilityProviderKind Kind,
    string ScopeKey,
    ScopeStatus Status,
    string? RuleSetReference,
    bool Eligible,
    string? RejectionReason);

/// <summary>单个能力槽位的提供者选择决策，供计划快照与结果审计。</summary>
public sealed record CapabilityProviderDecision(
    string Capability,
    string? SelectedProviderReference,
    CapabilityProviderKind? SelectedKind,
    string? SelectedScopeKey,
    string? RuleSetReference,
    string SelectionSource,
    IReadOnlyList<CapabilityProviderCandidateDecision> Candidates);
