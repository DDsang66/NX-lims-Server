using System.Text;
using OdmNx.Host.Application.Contracts;
using OdmNx.Host.Application.Interfaces;
using OdmNx.ParamEngine.Core.Evaluation;

namespace OdmNx.Host.Application.Services;

/// <summary>
/// 中性运行记录应用服务：包装求值并保存、查询、确定性回放与当前配置重评估。
/// 不感知 CheckListItem 等外部业务单据，外部只通过 RunId/ExternalReference 关联。
/// </summary>
public sealed class EvaluationRunService : IEvaluationRunService
{
    private readonly IEvaluationOrchestrator _orchestrator;
    private readonly IEvaluationRunStore _store;
    private readonly IClock _clock;
    private readonly EvaluationRunPersistenceOptions _options;

    /// <summary>注入编排器、运行记录仓储、时钟与持久化配置。</summary>
    public EvaluationRunService(
        IEvaluationOrchestrator orchestrator,
        IEvaluationRunStore store,
        IClock clock,
        EvaluationRunPersistenceOptions? options = null)
    {
        _orchestrator = orchestrator ?? throw new ArgumentNullException(nameof(orchestrator));
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _options = options ?? new EvaluationRunPersistenceOptions();
    }

    /// <inheritdoc />
    public async Task<Result<EvaluationRunResult>> EvaluateAndStoreAsync(
        EvaluationRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request is null)
            return Result<EvaluationRunResult>.Fail(HostErrorCodes.InvalidRequest, "Evaluation request is required.");

        var result = await _orchestrator.EvaluateAsync(request, cancellationToken);
        if (result.IsFailure)
            return Result<EvaluationRunResult>.Fail(result.Error!);

        var run = result.Value!;
        var (resultJson, traceTruncated) = SerializeResult(run);
        var record = new EvaluationRunRecord(
            run.RunId,
            run.TestItemId,
            run.BuyerId,
            run.StandardIds,
            run.Outcome,
            run.Validation.Status,
            run.Validation.RequiresManualReview,
            run.ExternalReference,
            EvaluationRunRecordVersion.Current,
            EvaluationRunJson.Serialize(request),
            resultJson,
            traceTruncated,
            run.EvaluatedAtUtc,
            _clock.UtcNow);
        await _store.AddAsync(record, cancellationToken);
        return result;
    }

    /// <inheritdoc />
    public async Task<Result<EvaluationRunRecord>> GetRecordAsync(
        Guid runId,
        CancellationToken cancellationToken = default)
    {
        var record = await _store.GetAsync(runId, cancellationToken);
        return record is null
            ? Result<EvaluationRunRecord>.Fail(
                HostErrorCodes.NotFound,
                $"Evaluation run '{runId}' was not found.")
            : Result<EvaluationRunRecord>.Ok(record);
    }

    /// <inheritdoc />
    public async Task<Result<EvaluationRunResult>> GetResultAsync(
        Guid runId,
        CancellationToken cancellationToken = default)
    {
        var recordResult = await GetRecordAsync(runId, cancellationToken);
        if (recordResult.IsFailure)
            return Result<EvaluationRunResult>.Fail(recordResult.Error!);

        try
        {
            return Result<EvaluationRunResult>.Ok(
                EvaluationRunJson.Deserialize<EvaluationRunResult>(recordResult.Value!.ResultJson));
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.Text.Json.JsonException)
        {
            return Result<EvaluationRunResult>.Fail(
                HostErrorCodes.InternalError,
                $"Stored evaluation result for run '{runId}' could not be deserialized: {ex.Message}");
        }
    }

    /// <inheritdoc />
    public async Task<Result<EvaluationRunQueryResult>> QueryAsync(
        EvaluationRunQuery query,
        CancellationToken cancellationToken = default)
    {
        if (query is null)
            return Result<EvaluationRunQueryResult>.Fail(
                HostErrorCodes.InvalidRequest,
                "Evaluation run query is required.");

        return Result<EvaluationRunQueryResult>.Ok(await _store.QueryAsync(query, cancellationToken));
    }

    /// <inheritdoc />
    public async Task<Result<EvaluationReplayResult>> ReplayAsync(
        Guid runId,
        CancellationToken cancellationToken = default)
    {
        var recordResult = await GetRecordAsync(runId, cancellationToken);
        if (recordResult.IsFailure)
            return Result<EvaluationReplayResult>.Fail(recordResult.Error!);

        var record = recordResult.Value!;
        try
        {
            var request = EvaluationRunJson.Deserialize<EvaluationRequest>(record.RequestJson);
            var storedResult = EvaluationRunJson.Deserialize<EvaluationRunResult>(record.ResultJson);
            var replayResult = await _orchestrator.ReplayAsync(request, storedResult, cancellationToken);
            if (replayResult.IsFailure)
                return Result<EvaluationReplayResult>.Fail(replayResult.Error!);

            var replayed = replayResult.Value!;
            var differences = EvaluationRunComparer.Compare(storedResult, replayed, record.TraceTruncated);
            return Result<EvaluationReplayResult>.Ok(new EvaluationReplayResult(
                runId,
                differences.Count == 0,
                replayed,
                differences,
                record.TraceTruncated));
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.Text.Json.JsonException)
        {
            return Result<EvaluationReplayResult>.Fail(
                HostErrorCodes.InternalError,
                $"Evaluation run '{runId}' could not be replayed: {ex.Message}");
        }
    }

    /// <inheritdoc />
    public async Task<Result<EvaluationRunResult>> ReevaluateWithCurrentConfigAsync(
        Guid runId,
        CancellationToken cancellationToken = default)
    {
        var recordResult = await GetRecordAsync(runId, cancellationToken);
        if (recordResult.IsFailure)
            return Result<EvaluationRunResult>.Fail(recordResult.Error!);

        try
        {
            var request = EvaluationRunJson.Deserialize<EvaluationRequest>(recordResult.Value!.RequestJson);
            return await _orchestrator.EvaluateAsync(request, cancellationToken);
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.Text.Json.JsonException)
        {
            return Result<EvaluationRunResult>.Fail(
                HostErrorCodes.InternalError,
                $"Stored evaluation request for run '{runId}' could not be deserialized: {ex.Message}");
        }
    }

    private (string ResultJson, bool TraceTruncated) SerializeResult(EvaluationRunResult result)
    {
        var json = EvaluationRunJson.Serialize(result);
        if (_options.MaxResultJsonBytes <= 0 ||
            Encoding.UTF8.GetByteCount(json) <= _options.MaxResultJsonBytes)
        {
            return (json, false);
        }

        var trimmed = result with
        {
            LayerExecutions = result.LayerExecutions
                .Select(layer => layer with { RuleTraces = Array.Empty<RuleMatchTrace>() })
                .ToArray()
        };
        return (EvaluationRunJson.Serialize(trimmed), true);
    }
}
