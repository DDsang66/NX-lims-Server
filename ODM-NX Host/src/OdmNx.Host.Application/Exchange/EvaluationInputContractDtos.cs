using System.Text.Json.Serialization;
using OdmNx.Host.Application.Contracts;
using OdmNx.Host.Domain.Enums;

namespace OdmNx.Host.Application.Exchange;

/// <summary>计算输入契约（Condition Context Contract）版本常量。</summary>
public static class HostEvaluationInputContract
{
    /// <summary>当前输入契约版本。</summary>
    public const string CurrentVersion = HostEvaluationExchangeContract.CurrentVersion;
}

/// <summary>输入字段的上下文来源分类。</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum EvaluationInputFieldSource
{
    /// <summary>外部调用方需要填写/映射的输入字段。</summary>
    ExternalInput = 1,

    /// <summary>Host 自动注入的上下文（如 Manual.SelectedPackage.* / MenuName）。</summary>
    HostInjected = 2,

    /// <summary>控制策略规则计算得到的字段（如 Mode）。</summary>
    PolicyDerived = 3,

    /// <summary>标准/能力提供者等前序规则层产出的字段。</summary>
    LayerOutput = 4
}

/// <summary>输入契约定向查询请求 v1（中性标识，不携带外部业务类型）。</summary>
public sealed record EvaluationInputContractRequestV1
{
    /// <summary>协议版本。</summary>
    public string ContractVersion { get; init; } = HostEvaluationInputContract.CurrentVersion;

    /// <summary>测试项业务标识。</summary>
    public string TestItemId { get; init; } = string.Empty;

    /// <summary>本次选择的标准集合。</summary>
    public IReadOnlyList<string> StandardIds { get; init; } = Array.Empty<string>();

    /// <summary>可选买家标识。</summary>
    public string? BuyerId { get; init; }

    /// <summary>已选套餐/套餐行（用于纳入对应套餐行规则集与能力绑定）。</summary>
    public IReadOnlyList<EvaluationExchangePackageSelectionInputV1> PackageSelections { get; init; } =
        Array.Empty<EvaluationExchangePackageSelectionInputV1>();

    /// <summary>显式能力提供者选择。</summary>
    public IReadOnlyList<EvaluationExchangeCapabilitySelectionInputV1> CapabilitySelections { get; init; } =
        Array.Empty<EvaluationExchangeCapabilitySelectionInputV1>();
}

/// <summary>输入契约成功响应信封 v1。</summary>
public sealed record EvaluationInputContractSuccessResponseV1
{
    /// <summary>协议版本。</summary>
    public string ContractVersion { get; init; } = HostEvaluationInputContract.CurrentVersion;

    /// <summary>固定为 true。</summary>
    public bool Success { get; init; } = true;

    /// <summary>输入契约数据。</summary>
    public EvaluationInputContractV1 Data { get; init; } = new();
}

/// <summary>输入契约失败响应信封 v1。</summary>
public sealed record EvaluationInputContractErrorResponseV1
{
    /// <summary>协议版本。</summary>
    public string ContractVersion { get; init; } = HostEvaluationInputContract.CurrentVersion;

    /// <summary>固定为 false。</summary>
    public bool Success { get; init; }

    /// <summary>结构化错误。</summary>
    public EvaluationExchangeErrorV1 Error { get; init; } = new(string.Empty, string.Empty, Array.Empty<string>());
}

/// <summary>单个输入字段描述。</summary>
public sealed record EvaluationInputFieldV1
{
    /// <summary>条件上下文路径（如 BuyerCode / FiberContent.Category）。</summary>
    public string Path { get; init; } = string.Empty;

    /// <summary>来源分类。</summary>
    public EvaluationInputFieldSource Source { get; init; }

    /// <summary>参数定义类型（无定义/嵌套字段时可为 null）。</summary>
    public ParamValueType? ValueType { get; init; }

    /// <summary>展示名（来自 ParamDefinition）。</summary>
    public string? DisplayName { get; init; }

    /// <summary>描述。</summary>
    public string? Description { get; init; }

    /// <summary>单位。</summary>
    public string? Unit { get; init; }

    /// <summary>允许值（来自 ParamDefinition）。</summary>
    public IReadOnlyList<object?>? AllowedValues { get; init; }

    /// <summary>精度（来自 ParamDefinition）。</summary>
    public int? Precision { get; init; }

    /// <summary>外部输入是否静态必填（仅 ExternalInput 有意义）。</summary>
    public bool Required { get; init; }

    /// <summary>是否因条件分支/规则条件而在特定场景下需要（仅 ExternalInput 有意义）。</summary>
    public bool ConditionallyRequired { get; init; }

    /// <summary>需求缺失策略（若由 TestItem/Binding 需求声明）。</summary>
    public RequirementMissingPolicy? MissingPolicy { get; init; }

    /// <summary>需求默认值。</summary>
    public object? DefaultValue { get; init; }

    /// <summary>关联的需求组 Key 集合。</summary>
    public IReadOnlyList<string> RequirementGroups { get; init; } = Array.Empty<string>();

    /// <summary>引用来源（需求/规则集/贡献/策略等）。</summary>
    public IReadOnlyList<string> UsedBy { get; init; } = Array.Empty<string>();

    /// <summary>产出方（规则集层/贡献作用域等）。</summary>
    public IReadOnlyList<string> ProducedBy { get; init; } = Array.Empty<string>();
}

/// <summary>需求组上下文描述。</summary>
public sealed record EvaluationInputRequirementGroupV1(
    string GroupKey,
    string? DisplayName,
    RequirementGroupRole Role,
    string? ActivationConditionJson,
    IReadOnlyList<string> ConditionInputs,
    IReadOnlyList<string> RequirementParams);

/// <summary>Host 计算输入契约 v1。</summary>
public sealed record EvaluationInputContractV1
{
    /// <summary>协议版本。</summary>
    public string ContractVersion { get; init; } = HostEvaluationInputContract.CurrentVersion;

    /// <summary>测试项标识。</summary>
    public string TestItemId { get; init; } = string.Empty;

    /// <summary>买家标识。</summary>
    public string? BuyerId { get; init; }

    /// <summary>标准集合。</summary>
    public IReadOnlyList<string> StandardIds { get; init; } = Array.Empty<string>();

    /// <summary>本次契约分析涉及的全部规则集 Reference。</summary>
    public IReadOnlyList<string> RuleSetReferences { get; init; } = Array.Empty<string>();

    /// <summary>全部输入/上下文/派生字段描述。</summary>
    public IReadOnlyList<EvaluationInputFieldV1> Fields { get; init; } = Array.Empty<EvaluationInputFieldV1>();

    /// <summary>TestItem 需求组及激活条件字段。</summary>
    public IReadOnlyList<EvaluationInputRequirementGroupV1> RequirementGroups { get; init; } =
        Array.Empty<EvaluationInputRequirementGroupV1>();

    /// <summary>契约分析诊断（缺失规则集、未声明字段、非法条件等）。</summary>
    public IReadOnlyList<EvaluationExchangeDiagnosticV1> Diagnostics { get; init; } =
        Array.Empty<EvaluationExchangeDiagnosticV1>();
}

/// <summary>输入契约诊断稳定码。</summary>
public static class HostInputContractDiagnosticCodes
{
    /// <summary>外部输入字段缺少 ParamDefinition。</summary>
    public const string FieldUndeclared = "INPUT_CONTRACT_FIELD_UNDECLARED";

    /// <summary>引用的规则集发布快照不存在。</summary>
    public const string RuleSetNotFound = "INPUT_CONTRACT_RULESET_NOT_FOUND";

    /// <summary>规则集 JSON 无法解析。</summary>
    public const string RuleSetInvalid = "INPUT_CONTRACT_RULESET_INVALID";

    /// <summary>需求组激活条件 JSON 无法解析。</summary>
    public const string GroupConditionInvalid = "INPUT_CONTRACT_GROUP_CONDITION_INVALID";

    /// <summary>适用性策略条件 JSON 无法解析。</summary>
    public const string ApplicabilityConditionInvalid = "INPUT_CONTRACT_APPLICABILITY_CONDITION_INVALID";

    /// <summary>能力提供者声明未找到对应作用域。</summary>
    public const string CapabilityProviderNotFound = "INPUT_CONTRACT_CAPABILITY_PROVIDER_NOT_FOUND";
}
