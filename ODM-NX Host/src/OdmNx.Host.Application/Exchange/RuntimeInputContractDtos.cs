using System.Text.Json.Serialization;
using OdmNx.Host.Application.Contracts;
using OdmNx.Host.Domain.Enums;

namespace OdmNx.Host.Application.Exchange;

/// <summary>运行时输入契约版本常量：只读试算控制层/需求组后反推需要填写的 Condition Context 字段。</summary>
public static class HostRuntimeInputContract
{
    /// <summary>当前运行时输入契约版本。</summary>
    public const string CurrentVersion = HostEvaluationExchangeContract.CurrentVersion;
}

/// <summary>运行时输入契约的一次解析状态。</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum RuntimeInputContractStatus
{
    /// <summary>所有必要输入/选择已就绪，无待填字段与待选阻塞。</summary>
    Resolved = 1,

    /// <summary>需要先选择套餐或能力提供者。</summary>
    RequiresSelection = 2,

    /// <summary>需要填写外部输入字段（NeedsInput 字段）。</summary>
    RequiresInput = 3,

    /// <summary>整体不适用，无需继续填写。</summary>
    NotApplicable = 4,

    /// <summary>运行时编排被配置问题阻塞，需查看 Diagnostics。</summary>
    Blocked = 5
}

/// <summary>需要前端补充的选择项类型。</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum RuntimeSelectionRequirementKind
{
    /// <summary>套餐/套餐行选择。</summary>
    PackageSelection = 1,

    /// <summary>能力提供者选择。</summary>
    CapabilityProvider = 2
}

/// <summary>需求组在本次运行时上下文中的激活状态。</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum RuntimeRequirementGroupActivationStatus
{
    /// <summary>激活条件为真（或无激活条件）。</summary>
    Active = 1,

    /// <summary>激活条件为假。</summary>
    Inactive = 2,

    /// <summary>激活条件因缺失/不可转换字段求值为 Unknown。</summary>
    Unknown = 3,

    /// <summary>被适用性策略判定为 N/A。</summary>
    NotApplicable = 4
}

/// <summary>运行时输入契约请求 v1（仅依赖 TestItem/Standard/Buyer，可选带入已填输入与选择）。</summary>
public sealed record RuntimeInputContractRequestV1
{
    /// <summary>协议版本，当前必须为 1.0。</summary>
    public string ContractVersion { get; init; } = HostRuntimeInputContract.CurrentVersion;

    /// <summary>测试项业务标识。</summary>
    public string TestItemId { get; init; } = string.Empty;

    /// <summary>本次选择的标准集合。</summary>
    public IReadOnlyList<string> StandardIds { get; init; } = Array.Empty<string>();

    /// <summary>可选买家标识（与买家编码一致；用于买家作用域与 BuyerCode 自动映射）。</summary>
    public string? BuyerId { get; init; }

    /// <summary>前端已填写的运行期输入（用于判断是否已提供，并作为控制层试算输入）。</summary>
    public IReadOnlyDictionary<string, object?> Inputs { get; init; } =
        new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);

    /// <summary>外部/人工显式套餐选择；为空时按买家默认策略自动选择。</summary>
    public IReadOnlyList<EvaluationExchangePackageSelectionInputV1> PackageSelections { get; init; } =
        Array.Empty<EvaluationExchangePackageSelectionInputV1>();

    /// <summary>外部/人工显式能力提供者选择。</summary>
    public IReadOnlyList<EvaluationExchangeCapabilitySelectionInputV1> CapabilitySelections { get; init; } =
        Array.Empty<EvaluationExchangeCapabilitySelectionInputV1>();
}

/// <summary>运行时输入契约成功响应信封 v1。</summary>
public sealed record RuntimeInputContractSuccessResponseV1
{
    public string ContractVersion { get; init; } = HostRuntimeInputContract.CurrentVersion;
    public bool Success { get; init; } = true;
    public RuntimeInputContractV1 Data { get; init; } = new();
}

/// <summary>运行时输入契约失败响应信封 v1。</summary>
public sealed record RuntimeInputContractErrorResponseV1
{
    public string ContractVersion { get; init; } = HostRuntimeInputContract.CurrentVersion;
    public bool Success { get; init; }
    public EvaluationExchangeErrorV1 Error { get; init; } =
        new(string.Empty, string.Empty, Array.Empty<string>());
}

/// <summary>运行时契约解析出的套餐选择。</summary>
public sealed record RuntimePackageSelectionV1(
    string PackageId,
    string? PackageVersion,
    string? PackageLineId,
    string? MenuName,
    string? RuleSetRef,
    int? Priority,
    bool IsDefault,
    string SelectedBy,
    string? TestItemId);

/// <summary>选择需求的可选项（套餐或能力提供者）。</summary>
public sealed record RuntimeSelectionOptionV1(
    string Value,
    string? LineId = null,
    string? Label = null);

/// <summary>需要前端补充的选择项（套餐冲突、能力提供者冲突等）。</summary>
public sealed record RuntimeSelectionRequirementV1(
    RuntimeSelectionRequirementKind Kind,
    string? Target,
    string Message,
    IReadOnlyList<RuntimeSelectionOptionV1> Options);

/// <summary>运行时输入字段描述（在静态字段元数据基础上附加当前请求的填写状态）。</summary>
public sealed record RuntimeInputFieldV1
{
    /// <summary>条件上下文路径（如 BuyerCode / FiberContent.Category）。</summary>
    public string Path { get; init; } = string.Empty;

    /// <summary>前端应填写的输入路径：嵌套字段指向其根字段（如 FiberContent）；非嵌套字段与 Path 相同。</summary>
    public string InputPath { get; init; } = string.Empty;

    /// <summary>是否为嵌套派生路径（Path 与 InputPath 不同）。</summary>
    public bool Nested { get; init; }

    /// <summary>来源分类。</summary>
    public EvaluationInputFieldSource Source { get; init; }

    /// <summary>参数定义类型（无定义/嵌套字段时可为 null）。</summary>
    public ParamValueType? ValueType { get; init; }

    /// <summary>展示名。</summary>
    public string? DisplayName { get; init; }

    /// <summary>描述。</summary>
    public string? Description { get; init; }

    /// <summary>单位。</summary>
    public string? Unit { get; init; }

    /// <summary>允许值。</summary>
    public IReadOnlyList<object?>? AllowedValues { get; init; }

    /// <summary>精度。</summary>
    public int? Precision { get; init; }

    /// <summary>是否静态必填（仅 ExternalInput 有意义）。</summary>
    public bool Required { get; init; }

    /// <summary>是否条件必填（仅 ExternalInput 有意义）。</summary>
    public bool ConditionallyRequired { get; init; }

    /// <summary>当前请求是否已提供该外部输入（含 BuyerId→BuyerCode 自动映射与嵌套字段随根字段提供）。</summary>
    public bool Provided { get; init; }

    /// <summary>是否需要前端立即填写：ExternalInput 且非嵌套、未提供、Required 或 ConditionallyRequired。</summary>
    public bool NeedsInput { get; init; }

    /// <summary>需求缺失策略。</summary>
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

/// <summary>需求组在运行时契约中的激活状态与输入信息。</summary>
public sealed record RuntimeRequirementGroupV1(
    string GroupKey,
    string? DisplayName,
    RequirementGroupRole Role,
    RuntimeRequirementGroupActivationStatus ActivationStatus,
    string? ActivationConditionJson,
    IReadOnlyList<string> ConditionInputs,
    IReadOnlyList<string> RequirementParams,
    IReadOnlyList<string> RequiredCapabilities);

/// <summary>运行时输入契约 v1。</summary>
public sealed record RuntimeInputContractV1
{
    public string ContractVersion { get; init; } = HostRuntimeInputContract.CurrentVersion;
    public string TestItemId { get; init; } = string.Empty;
    public string? BuyerId { get; init; }
    public IReadOnlyList<string> StandardIds { get; init; } = Array.Empty<string>();

    /// <summary>本次解析状态。</summary>
    public RuntimeInputContractStatus ResolutionStatus { get; init; }

    /// <summary>若适用性/编排已完成，返回适用性结论；未完成时为空。</summary>
    public EvaluationOutcome? ApplicabilityOutcome { get; init; }

    /// <summary>本次解析涉及的全部规则集 Reference。</summary>
    public IReadOnlyList<string> RuleSetReferences { get; init; } = Array.Empty<string>();

    /// <summary>本次解析得到的套餐选择（显式或自动）。</summary>
    public IReadOnlyList<RuntimePackageSelectionV1> PackageSelections { get; init; } =
        Array.Empty<RuntimePackageSelectionV1>();

    /// <summary>控制层试算产出（供需求组激活与调试）。</summary>
    public IReadOnlyDictionary<string, object?> ControlOutputs { get; init; } =
        new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);

    /// <summary>已激活需求组 Key 列表（按 TestItem 声明顺序）。</summary>
    public IReadOnlyList<string> ActiveRequirementGroups { get; init; } = Array.Empty<string>();

    /// <summary>全部需求组及其激活状态。</summary>
    public IReadOnlyList<RuntimeRequirementGroupV1> RequirementGroups { get; init; } =
        Array.Empty<RuntimeRequirementGroupV1>();

    /// <summary>全部字段元数据与当前填写状态。</summary>
    public IReadOnlyList<RuntimeInputFieldV1> Fields { get; init; } = Array.Empty<RuntimeInputFieldV1>();

    /// <summary>当前需要前端填写的字段路径（去重后的 InputPath）。</summary>
    public IReadOnlyList<string> PendingInputs { get; init; } = Array.Empty<string>();

    /// <summary>当前需要前端补充的选择项（如多套餐冲突、多能力提供者冲突）。</summary>
    public IReadOnlyList<RuntimeSelectionRequirementV1> SelectionRequirements { get; init; } =
        Array.Empty<RuntimeSelectionRequirementV1>();

    /// <summary>静态契约分析 + 运行时试算诊断。</summary>
    public IReadOnlyList<EvaluationExchangeDiagnosticV1> Diagnostics { get; init; } =
        Array.Empty<EvaluationExchangeDiagnosticV1>();
}

/// <summary>运行时输入契约诊断稳定码。</summary>
public static class HostRuntimeInputContractDiagnosticCodes
{
    /// <summary>多套餐无法自动裁决，需要前端选择套餐/套餐行。</summary>
    public const string PackageSelectionRequired = "RUNTIME_CONTRACT_PACKAGE_SELECTION_REQUIRED";

    /// <summary>多能力提供者无法自动裁决，需要前端选择提供者。</summary>
    public const string CapabilitySelectionRequired = "RUNTIME_CONTRACT_CAPABILITY_SELECTION_REQUIRED";

    /// <summary>运行时编排试算失败，当前契约只能提供静态字段与部分控制层结果。</summary>
    public const string ResolutionBlocked = "RUNTIME_CONTRACT_RESOLUTION_BLOCKED";

    /// <summary>控制层试算失败。</summary>
    public const string ControlLayerEvaluationFailed = "RUNTIME_CONTRACT_CONTROL_LAYER_FAILED";
}
