using OdmNx.Host.Application.Contracts;
using OdmNx.Host.Application.Exchange;
using OdmNx.Host.Application.Interfaces;

namespace NX_lims_Softlines_Command_System.src.Application.Service.OdmNxAdapter
{
    /// <summary>进程内传输实现：直接调用 Host IEvaluationRunService，并使用 P8-07 契约 DTO 作为边界。</summary>
    internal sealed class InProcessOdmNxEvaluationTransport : IOdmNxEvaluationTransport
    {
        private readonly IEvaluationRunService _evaluationRunService;

        public InProcessOdmNxEvaluationTransport(IEvaluationRunService evaluationRunService)
        {
            _evaluationRunService = evaluationRunService ?? throw new ArgumentNullException(nameof(evaluationRunService));
        }

        public async Task<Result<EvaluationExchangeResultV1>> EvaluateAsync(
            EvaluationExchangeRequestV1 request,
            CancellationToken cancellationToken = default)
        {
            var mapped = EvaluationExchangeJson.ToInternalRequest(request);
            if (mapped.IsFailure)
                return Result<EvaluationExchangeResultV1>.Fail(mapped.Error!);

            var result = await _evaluationRunService.EvaluateAndStoreAsync(mapped.Value!, cancellationToken);
            if (result.IsFailure)
                return Result<EvaluationExchangeResultV1>.Fail(result.Error!);

            return Result<EvaluationExchangeResultV1>.Ok(EvaluationExchangeMapper.ToExternal(result.Value!));
        }
    }
}
