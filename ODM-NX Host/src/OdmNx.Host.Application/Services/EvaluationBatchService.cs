using OdmNx.Host.Application.Contracts;
using OdmNx.Host.Application.Exchange;
using OdmNx.Host.Application.Interfaces;
using OdmNx.ParamEngine.Core.Evaluation;

namespace OdmNx.Host.Application.Services;

/// <summary>
/// 批量求值应用服务：按请求顺序逐项执行独立的单条求值，隔离单条失败，
/// 不共享 Inputs/套餐选择，不新增批量领域模型或批量持久化表。
/// </summary>
public sealed class EvaluationBatchService : IEvaluationBatchService
{
    private readonly IEvaluationRunService _runService;
    private readonly IClock _clock;
    private readonly EvaluationBatchOptions _options;

    /// <summary>注入单条求值服务、时钟与批量配置。</summary>
    public EvaluationBatchService(
        IEvaluationRunService runService,
        IClock clock,
        EvaluationBatchOptions? options = null)
    {
        _runService = runService ?? throw new ArgumentNullException(nameof(runService));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _options = options ?? new EvaluationBatchOptions();
    }

    /// <inheritdoc />
    public async Task<Result<EvaluationBatchResultV1>> EvaluateAsync(
        EvaluationBatchRequestV1 request,
        CancellationToken cancellationToken = default)
    {
        var envelopeError = ValidateEnvelope(request);
        if (envelopeError is not null)
            return Result<EvaluationBatchResultV1>.Fail(envelopeError);

        var items = new List<EvaluationBatchItemResultV1>(request.Items.Count);
        foreach (var item in request.Items)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var itemKey = item.ItemKey.Trim();

            if (item.Request is null)
            {
                items.Add(Failure(
                    itemKey,
                    new ApplicationError(
                        HostErrorCodes.InvalidRequest,
                        $"Evaluation batch item '{itemKey}' requires a request.")));
                continue;
            }

            var internalRequest = EvaluationExchangeJson.ToInternalRequest(item.Request);
            if (internalRequest.IsFailure)
            {
                items.Add(Failure(itemKey, internalRequest.Error!));
                continue;
            }

            Result<EvaluationRunResult> runResult;
            try
            {
                runResult = await _runService.EvaluateAndStoreAsync(
                    internalRequest.Value!,
                    cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                runResult = Result<EvaluationRunResult>.Fail(
                    HostErrorCodes.InternalError,
                    $"Unexpected error while evaluating evaluation batch item '{itemKey}': {ex.Message}");
            }

            if (runResult.IsFailure)
            {
                items.Add(Failure(itemKey, runResult.Error!));
                continue;
            }

            items.Add(new EvaluationBatchItemResultV1
            {
                ItemKey = itemKey,
                Success = true,
                Data = EvaluationExchangeMapper.ToExternal(runResult.Value!)
            });
        }

        var succeeded = items.Count(item => item.Success);
        var requiresManualReview = items.Count(item =>
            item.Success && item.Data?.Validation.RequiresManualReview == true);

        return Result<EvaluationBatchResultV1>.Ok(new EvaluationBatchResultV1
        {
            BatchId = Guid.NewGuid(),
            Summary = new EvaluationBatchSummaryV1
            {
                Total = items.Count,
                Succeeded = succeeded,
                Failed = items.Count - succeeded,
                RequiresManualReview = requiresManualReview
            },
            Items = items,
            EvaluatedAtUtc = _clock.UtcNow
        });
    }

    private ApplicationError? ValidateEnvelope(EvaluationBatchRequestV1? request)
    {
        if (request is null)
            return new ApplicationError(
                HostErrorCodes.InvalidRequest,
                "Evaluation batch request is required.");

        if (!string.Equals(
                request.ContractVersion?.Trim(),
                HostEvaluationBatchContract.CurrentVersion,
                StringComparison.Ordinal))
        {
            return new ApplicationError(
                HostErrorCodes.InvalidRequest,
                $"Unsupported evaluation batch contractVersion '{request.ContractVersion}'; expected '{HostEvaluationBatchContract.CurrentVersion}'.");
        }

        if (request.Items is null || request.Items.Count == 0)
            return new ApplicationError(
                HostErrorCodes.InvalidRequest,
                "Evaluation batch must contain at least one item.");

        var maxItems = ResolveMaxItems();
        if (request.Items.Count > maxItems)
        {
            return new ApplicationError(
                HostErrorCodes.InvalidRequest,
                $"Evaluation batch contains {request.Items.Count} items, exceeding the configured maximum of {maxItems}.",
                new[] { maxItems.ToString() });
        }

        var itemKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in request.Items)
        {
            if (item is null)
            {
                return new ApplicationError(
                    HostErrorCodes.InvalidRequest,
                    "Evaluation batch items must not be null.");
            }

            var itemKey = item.ItemKey?.Trim();
            if (string.IsNullOrWhiteSpace(itemKey))
            {
                return new ApplicationError(
                    HostErrorCodes.InvalidRequest,
                    "Each evaluation batch item requires a non-empty itemKey.");
            }

            if (!itemKeys.Add(itemKey))
            {
                return new ApplicationError(
                    HostErrorCodes.InvalidRequest,
                    $"Duplicate evaluation batch itemKey '{itemKey}'.",
                    new[] { itemKey });
            }
        }

        return null;
    }

    private int ResolveMaxItems()
        => _options.MaxItems > 0 ? _options.MaxItems : new EvaluationBatchOptions().MaxItems;

    private static EvaluationBatchItemResultV1 Failure(string itemKey, ApplicationError error)
        => new()
        {
            ItemKey = itemKey,
            Success = false,
            Error = new EvaluationExchangeErrorV1(
                error.Code,
                error.Message,
                error.Details.ToArray())
        };
}
