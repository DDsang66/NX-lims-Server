using System.Text.Json.Serialization;
using OdmNx.ParamEngine.Core.Expressions;

namespace OdmNx.ParamEngine.Core.Evaluation;

/// <summary>
/// 计算请求的 Trace 级别：默认返回规则级 Trace，None 用于只关心参数结果的高频调用。
/// 对外 JSON 契约固定使用字符串形式（"None" / "Rules"）。
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum EvaluationTraceLevel
{
    /// <summary>不收集 Trace，规则命中/未命中过程仅通过 Telemetry 观测。</summary>
    None = 0,

    /// <summary>返回每条规则级的 RuleMatchTrace（默认行为）。</summary>
    Rules = 1
}

/// <summary>
/// Host-to-engine request. External identifiers are opaque strings; the core never queries host tables.
/// </summary>
public sealed record ParamEvaluationRequest
{
    public string TestItemId { get; init; } = string.Empty;

    public IReadOnlyList<string> StandardIds { get; init; } = Array.Empty<string>();

    public IReadOnlyDictionary<string, object?> Conditions { get; init; } =
        new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);

    public string? BuyerCode { get; init; }

    public bool IsIndividualTraveler { get; init; }

    /// <summary>
    /// Optional pinned rule-set version. Null means the currently active version.
    /// </summary>
    public string? RuleSetVersion { get; init; }

    /// <summary>
    /// Trace 详细级别；默认 Rules。None 时响应中的 RuleTraces 为空集合，参数结果不变。
    /// </summary>
    public EvaluationTraceLevel TraceLevel { get; init; } = EvaluationTraceLevel.Rules;
}

/// <summary>
/// 计算产出的参数集合
/// </summary>
public sealed record ParamEvaluationResult
{
    public string RuleSetVersion { get; init; } = string.Empty;

    public IReadOnlyDictionary<string, object?> Parameters { get; init; } =
        new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyList<RuleMatchTrace> RuleTraces { get; init; } = Array.Empty<RuleMatchTrace>();
}

/// <summary>
/// 规则配置定义
/// </summary>
public sealed record RuleDefinition
{
    public string RuleId { get; init; } = string.Empty;

    /// <summary>Lower number means higher priority.</summary>
    public int Priority { get; init; }

    public bool IsActive { get; init; } = true;

    /// <summary>
    /// V1 semantics: when a matched rule sets this, evaluation stops after the rule.
    /// </summary>
    public bool StopOnMatch { get; init; }

    public ConditionNode Condition { get; init; } = new AndNode(Array.Empty<ConditionNode>());

    /// <summary>
    /// Actions executed after the condition matches. Multiple assignments are applied in order.
    /// </summary>
    public IReadOnlyList<AssignAction> Actions { get; init; } = Array.Empty<AssignAction>();
}

/// <summary>
/// Assignment action: evaluate a value expression and write it to a parameter.
/// Transformers are represented as <see cref="FunctionExpression"/> inside <see cref="Value"/>.
/// </summary>
public sealed record AssignAction
{
    public string TargetParameter { get; init; } = string.Empty;

    public ValueExpression Value { get; init; } = new LiteralExpression();

    /// <summary>
    /// When true and the value is Missing/Failed, the action is skipped and a warning is recorded
    /// unless <see cref="DefaultValue"/> provides a fallback.
    /// </summary>
    public bool IsRequired { get; init; }

    public object? DefaultValue { get; init; }
}

public sealed record RuleSetSnapshot
{
    public const string CurrentSchemaVersion = "1.0";

    public string Version { get; init; } = "0";

    public string SchemaVersion { get; init; } = CurrentSchemaVersion;

    public IReadOnlyList<RuleDefinition> Rules { get; init; } = Array.Empty<RuleDefinition>();
}

/// <summary>
/// 规则命中轨迹，记录规则执行的详细信息
/// 包括规则ID、参数名称、优先级、条件结果、是否匹配、分配的参数列表、警告信息和原因等。
/// 用于溯源、审计和调试规则执行过程中的问题。
/// </summary>
/// <summary>
/// 规则 Trace 的稳定结果码；宿主应依据这些常量做程序判断，而不是解析 Reason 文本。
/// </summary>
public static class RuleMatchReasonCodes
{
    /// <summary>条件为 True 且动作已执行。</summary>
    public const string Matched = "MATCHED";

    /// <summary>条件为 False，未命中。</summary>
    public const string NotMatched = "NOT_MATCHED";

    /// <summary>条件为 Unknown（缺失或无法转换的数据），未命中。</summary>
    public const string Unknown = "UNKNOWN";

    /// <summary>规则执行抛出异常，已按 v1 语义跳过并继续后续规则。</summary>
    public const string RuleExecutionFailed = "RULE_EXECUTION_FAILED";
}

public sealed record RuleMatchTrace
{
    public string RuleId { get; init; } = string.Empty;

    public string ParamName { get; init; } = string.Empty;

    public int Priority { get; init; }

    public TruthValue ConditionResult { get; init; }

    public bool Matched { get; init; }

    public IReadOnlyList<string> AssignedParameters { get; init; } = Array.Empty<string>();

    public IReadOnlyList<string> Warnings { get; init; } = Array.Empty<string>();

    /// <summary>
    /// 稳定原因码，取值见 <see cref="RuleMatchReasonCodes"/>。
    /// </summary>
    public string ReasonCode { get; init; } = string.Empty;

    /// <summary>
    /// 人类可读原因说明，仅用于诊断/展示，不应作为业务判断依据。
    /// </summary>
    public string? Reason { get; init; }
}
