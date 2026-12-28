using OdmNx.Host.Application.Contracts;
using OdmNx.ParamEngine.Core.Evaluation;

namespace OdmNx.Host.Application.Interfaces;

/// <summary>中性运行记录持久化端口（由 Infrastructure 实现 EF 持久化）。</summary>
public interface IEvaluationRunStore
{
    /// <summary>保存一条成功/NA 运行记录。</summary>
    Task AddAsync(EvaluationRunRecord record, CancellationToken cancellationToken = default);

    /// <summary>按 RunId 读取完整记录。</summary>
    Task<EvaluationRunRecord?> GetAsync(Guid runId, CancellationToken cancellationToken = default);

    /// <summary>按条件查询运行摘要。</summary>
    Task<EvaluationRunQueryResult> QueryAsync(
        EvaluationRunQuery query,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// 回放专用规则执行器抽象：允许按保存的精确 Reference 读取 Published/Active/Archived 快照，
/// 与正常求值只允许 Published/Active 的行为隔离。
/// </summary>
public interface IEvaluationReplayRuntime
{
    /// <summary>按保存的 RuleSetVersion Reference 执行一层 Core 规则集。</summary>
    Task<ParamEvaluationResult> EvaluateAsync(
        ParamEvaluationRequest request,
        CancellationToken cancellationToken = default);
}

/// <summary>中性运行记录应用服务：求值并保存、查询、确定性回放与当前配置重评估。</summary>
public interface IEvaluationRunService
{
    /// <summary>执行一次求值并在成功后保存运行记录。</summary>
    Task<Result<EvaluationRunResult>> EvaluateAndStoreAsync(
        EvaluationRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>按 RunId 读取运行记录。</summary>
    Task<Result<EvaluationRunRecord>> GetRecordAsync(
        Guid runId,
        CancellationToken cancellationToken = default);

    /// <summary>按 RunId 读取并反序列化结果。</summary>
    Task<Result<EvaluationRunResult>> GetResultAsync(
        Guid runId,
        CancellationToken cancellationToken = default);

    /// <summary>查询运行摘要。</summary>
    Task<Result<EvaluationRunQueryResult>> QueryAsync(
        EvaluationRunQuery query,
        CancellationToken cancellationToken = default);

    /// <summary>按保存的计划快照确定性回放并对比差异。</summary>
    Task<Result<EvaluationReplayResult>> ReplayAsync(
        Guid runId,
        CancellationToken cancellationToken = default);

    /// <summary>用保存的请求按当前配置重新评估（与确定性回放分开）。</summary>
    Task<Result<EvaluationRunResult>> ReevaluateWithCurrentConfigAsync(
        Guid runId,
        CancellationToken cancellationToken = default);
}
