using System.Text.Json.Serialization;
using OdmNx.Host.Application.Contracts;

namespace OdmNx.Host.Application.Exchange;

/// <summary>Host 批量求值交换协议版本常量。</summary>
public static class HostEvaluationBatchContract
{
    /// <summary>当前批量求值协议版本。</summary>
    public const string CurrentVersion = "1.0";
}

/// <summary>
/// 批量求值请求 v1：薄信封，每个条目都承载一条独立的 P8-07 单次求值请求。
/// 不对 Inputs/套餐选择做跨项隐式共享。
/// </summary>
public sealed record EvaluationBatchRequestV1
{
    /// <summary>协议版本，当前必须为 1.0。</summary>
    public string ContractVersion { get; init; } = HostEvaluationBatchContract.CurrentVersion;

    /// <summary>批次条目集合；调用方按顺序传入，Host 按顺序独立执行。</summary>
    public IReadOnlyList<EvaluationBatchItemRequestV1> Items { get; init; } =
        Array.Empty<EvaluationBatchItemRequestV1>();
}

/// <summary>批量求值请求中的单个条目。</summary>
public sealed record EvaluationBatchItemRequestV1
{
    /// <summary>调用方提供的批次内唯一关联键（忽略大小写比较）。</summary>
    public string ItemKey { get; init; } = string.Empty;

    /// <summary>独立的单条求值请求（P8-07 Host Evaluation Exchange v1）。</summary>
    public EvaluationExchangeRequestV1? Request { get; init; }
}

/// <summary>批量求值成功响应信封 v1（外层 success 表示批次被正常受理）。</summary>
public sealed record EvaluationBatchSuccessResponseV1
{
    /// <summary>协议版本。</summary>
    public string ContractVersion { get; init; } = HostEvaluationBatchContract.CurrentVersion;

    /// <summary>固定为 true；单个条目是否成功见 data.items[].success。</summary>
    public bool Success { get; init; } = true;

    /// <summary>批量结果数据。</summary>
    public EvaluationBatchResultV1 Data { get; init; } = new();
}

/// <summary>批量求值失败响应信封 v1（仅批次级错误使用）。</summary>
public sealed record EvaluationBatchErrorResponseV1
{
    /// <summary>协议版本。</summary>
    public string ContractVersion { get; init; } = HostEvaluationBatchContract.CurrentVersion;

    /// <summary>固定为 false。</summary>
    public bool Success { get; init; }

    /// <summary>批次级结构化错误。</summary>
    public EvaluationExchangeErrorV1 Error { get; init; } =
        new(string.Empty, string.Empty, Array.Empty<string>());
}

/// <summary>批量求值结果数据 v1。</summary>
public sealed record EvaluationBatchResultV1
{
    /// <summary>批次关联标识（仅用于日志/外部关联，不落库）。</summary>
    public Guid BatchId { get; init; }

    /// <summary>批次汇总计数。</summary>
    public EvaluationBatchSummaryV1 Summary { get; init; } = new();

    /// <summary>逐项结果，顺序与请求 Items 一致。</summary>
    public IReadOnlyList<EvaluationBatchItemResultV1> Items { get; init; } =
        Array.Empty<EvaluationBatchItemResultV1>();

    /// <summary>批次完成时间（UTC）。</summary>
    public DateTime EvaluatedAtUtc { get; init; }
}

/// <summary>批量求值汇总计数。</summary>
public sealed record EvaluationBatchSummaryV1
{
    /// <summary>条目总数。</summary>
    public int Total { get; init; }

    /// <summary>成功条目数（含需要人工评审但正常返回结果的条目）。</summary>
    public int Succeeded { get; init; }

    /// <summary>失败条目数。</summary>
    public int Failed { get; init; }

    /// <summary>成功条目中 Validation.RequiresManualReview = true 的数量。</summary>
    public int RequiresManualReview { get; init; }
}

/// <summary>批量求值中的单个条目结果；成功时仅填充 Data，失败时仅填充 Error。</summary>
public sealed record EvaluationBatchItemResultV1
{
    /// <summary>调用方提供的批次内唯一关联键。</summary>
    public string ItemKey { get; init; } = string.Empty;

    /// <summary>该条目是否成功得到求值结果。</summary>
    public bool Success { get; init; }

    /// <summary>成功时的 P8-07 求值结果投影。</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public EvaluationExchangeResultV1? Data { get; init; }

    /// <summary>失败时的结构化错误。</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public EvaluationExchangeErrorV1? Error { get; init; }
}
