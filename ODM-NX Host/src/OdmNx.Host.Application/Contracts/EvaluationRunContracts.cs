namespace OdmNx.Host.Application.Contracts;

/// <summary>中性运行记录内部 JSON 版本。</summary>
public static class EvaluationRunRecordVersion
{
    /// <summary>当前运行记录版本。</summary>
    public const string Current = "1.0";
}

/// <summary>中性运行记录：请求与结果以版本化 JSON 保存，外部只引用 RunId。</summary>
public sealed record EvaluationRunRecord(
    Guid RunId,
    string TestItemId,
    string? BuyerId,
    IReadOnlyList<string> StandardIds,
    EvaluationOutcome Outcome,
    ValidationStatus ValidationStatus,
    bool RequiresManualReview,
    string? ExternalReference,
    string RecordVersion,
    string RequestJson,
    string ResultJson,
    bool TraceTruncated,
    DateTime EvaluatedAtUtc,
    DateTime StoredAtUtc);

/// <summary>运行记录列表摘要（不加载大 JSON）。</summary>
public sealed record EvaluationRunSummary(
    Guid RunId,
    string TestItemId,
    string? BuyerId,
    EvaluationOutcome Outcome,
    ValidationStatus ValidationStatus,
    bool RequiresManualReview,
    string? ExternalReference,
    bool TraceTruncated,
    DateTime EvaluatedAtUtc,
    DateTime StoredAtUtc);

/// <summary>运行记录查询条件。</summary>
public sealed record EvaluationRunQuery(
    string? TestItemId = null,
    string? BuyerId = null,
    string? ExternalReference = null,
    EvaluationOutcome? Outcome = null,
    ValidationStatus? ValidationStatus = null,
    bool? RequiresManualReview = null,
    DateTime? FromEvaluatedAtUtc = null,
    DateTime? ToEvaluatedAtUtc = null,
    int Limit = 50,
    int Offset = 0);

/// <summary>运行记录查询结果与总数。</summary>
public sealed record EvaluationRunQueryResult(
    IReadOnlyList<EvaluationRunSummary> Items,
    int TotalCount);

/// <summary>回放差异项。</summary>
public sealed record EvaluationReplayDifference(
    string Category,
    string Path,
    string? StoredValue,
    string? ReplayedValue,
    string? Message);

/// <summary>基于保存计划快照的确定性回放结果。</summary>
public sealed record EvaluationReplayResult(
    Guid RunId,
    bool IsMatch,
    EvaluationRunResult Replayed,
    IReadOnlyList<EvaluationReplayDifference> Differences,
    bool TraceTruncated);

/// <summary>运行记录持久化配置。</summary>
public sealed class EvaluationRunPersistenceOptions
{
    /// <summary>结果 JSON 最大字节数；超过时裁剪 RuleTraces 并标记 TraceTruncated。</summary>
    public int MaxResultJsonBytes { get; set; } = 2 * 1024 * 1024;
}
