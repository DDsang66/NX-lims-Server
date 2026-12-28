using OdmNx.Host.Application.Contracts;

namespace OdmNx.Host.Infrastructure.Persistence.Entities;

/// <summary>evaluation_runs 表持久化实体（中性运行记录，不绑定外部业务单据）。</summary>
public sealed class EvaluationRunEntity
{
    /// <summary>运行标识（主键）。</summary>
    public Guid RunId { get; set; }

    /// <summary>测试项业务标识。</summary>
    public string TestItemId { get; set; } = string.Empty;

    /// <summary>买家业务标识（可选）。</summary>
    public string? BuyerId { get; set; }

    /// <summary>标准集合 JSON。</summary>
    public string StandardIdsJson { get; set; } = "[]";

    /// <summary>运行结论。</summary>
    public EvaluationOutcome Outcome { get; set; }

    /// <summary>验收状态。</summary>
    public ValidationStatus ValidationStatus { get; set; }

    /// <summary>是否需要人工裁定。</summary>
    public bool RequiresManualReview { get; set; }

    /// <summary>不透明外部关联号。</summary>
    public string? ExternalReference { get; set; }

    /// <summary>内部记录 JSON 版本。</summary>
    public string RecordVersion { get; set; } = string.Empty;

    /// <summary>规范化请求 JSON。</summary>
    public string RequestJson { get; set; } = string.Empty;

    /// <summary>结果 JSON（含计划/参数/来源/校验/Trace 或裁剪后的 Trace）。</summary>
    public string ResultJson { get; set; } = string.Empty;

    /// <summary>是否因大小阈值裁剪了 RuleTraces。</summary>
    public bool TraceTruncated { get; set; }

    /// <summary>原求值时间（UTC）。</summary>
    public DateTime EvaluatedAtUtc { get; set; }

    /// <summary>落库时间（UTC）。</summary>
    public DateTime StoredAtUtc { get; set; }
}
