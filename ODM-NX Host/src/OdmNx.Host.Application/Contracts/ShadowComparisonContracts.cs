using System.Text.Json.Serialization;
using OdmNx.Host.Application.Exchange;

namespace OdmNx.Host.Application.Contracts;

/// <summary>影子对比差异分类（P8-11）。</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ShadowDifferenceCategory
{
    /// <summary>旧链路结果疑似缺陷。</summary>
    LegacyBug = 1,

    /// <summary>新 Host 结果疑似缺陷。</summary>
    NewBug = 2,

    /// <summary>语义待确认。</summary>
    SemanticsToConfirm = 3,

    /// <summary>预期设计差异（例如新 Host N/A 约定）。</summary>
    ExpectedDesignDifference = 4
}

/// <summary>影子对比请求：旧链路参数快照 + 新 Host Exchange 成功结果。</summary>
public sealed record ShadowComparisonRequest
{
    /// <summary>对比场景标识。</summary>
    public string ScenarioId { get; init; } = string.Empty;

    /// <summary>旧链路 ParamSet 快照（ParamName → value）。</summary>
    public IReadOnlyDictionary<string, object?> LegacyParameters { get; init; } =
        new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);

    /// <summary>可选：旧链路参数来源提示（ParamName → 来源标识/规则集引用）。</summary>
    public IReadOnlyDictionary<string, string?>? LegacySourceHints { get; init; }

    /// <summary>新链路 Exchange v1 成功结果。</summary>
    public EvaluationExchangeResultV1 NewResult { get; init; } = new();

    /// <summary>可选：按参数名人工指定差异分类覆盖。</summary>
    public IReadOnlyDictionary<string, ShadowDifferenceCategory>? CategoryOverrides { get; init; }

    /// <summary>数值容差（绝对值，默认 0.0001）；用于判断数值等价。</summary>
    public decimal NumericTolerance { get; init; } = 0.0001m;
}

/// <summary>单条影子差异。</summary>
public sealed record ShadowComparisonDifference(
    ShadowDifferenceCategory Classification,
    string Scope,
    string Key,
    string? LegacyValue,
    string? NewValue,
    string Message);

/// <summary>影子对比报告。</summary>
public sealed record ShadowComparisonReport
{
    public string ScenarioId { get; init; } = string.Empty;
    public Guid? NewRunId { get; init; }
    public string TestItemId { get; init; } = string.Empty;
    public string? ExternalReference { get; init; }
    public int ComparedParameterCount { get; init; }
    public int MatchedParameterCount { get; init; }
    public int DifferenceCount { get; init; }
    public bool HasBlockingDifferences { get; init; }
    public IReadOnlyList<ShadowComparisonDifference> Differences { get; init; } =
        Array.Empty<ShadowComparisonDifference>();
    public DateTime ComparedAtUtc { get; init; }
}
