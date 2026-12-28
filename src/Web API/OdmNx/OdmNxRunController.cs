using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using NX_lims_Softlines_Command_System.src.Application.Contract.DTOs.OdmNxConfiguration;
using NX_lims_Softlines_Command_System.src.Application.Interface;
using NX_lims_Softlines_Command_System.src.Domain.Share;

namespace NX_lims_Softlines_Command_System.src.Web_API.OdmNx
{
    /// <summary>运行记录查询、结果读取、确定性回放与当前配置重评估 API。</summary>
    [ApiController]
    [Route("api/odm-nx/runs")]
    public sealed class OdmNxRunController : ControllerBase
    {
        private readonly IOdmNxEvaluationRunPort _runs;

        public OdmNxRunController(IOdmNxEvaluationRunPort runs)
        {
            _runs = runs ?? throw new ArgumentNullException(nameof(runs));
        }

        [HttpGet]
        public Task<Result<OdmNxRunQueryView>> QueryAsync(
            [FromQuery] OdmNxRunQueryRequest request,
            CancellationToken ct)
            => _runs.QueryAsync(request, ct);

        [HttpGet("{runId:guid}")]
        public Task<Result<OdmNxRunRecordView>> GetRecordAsync(Guid runId, CancellationToken ct)
            => _runs.GetRecordAsync(runId, ct);

        [HttpGet("{runId:guid}/result")]
        public async Task<IActionResult> GetResultAsync(Guid runId, CancellationToken ct)
        {
            var result = await _runs.GetResultExchangeJsonAsync(runId, ct);
            return result.IsFailure ? ExchangeErrorContent(result) : JsonContent(result.Value!);
        }

        [HttpPost("{runId:guid}/replay")]
        public Task<Result<OdmNxReplayView>> ReplayAsync(Guid runId, CancellationToken ct)
            => _runs.ReplayAsync(runId, ct);

        [HttpPost("{runId:guid}/reevaluate")]
        public async Task<IActionResult> ReevaluateAsync(Guid runId, CancellationToken ct)
        {
            var result = await _runs.ReevaluateWithCurrentConfigExchangeJsonAsync(runId, ct);
            return result.IsFailure ? ExchangeErrorContent(result) : JsonContent(result.Value!);
        }

        private ContentResult ExchangeErrorContent<T>(Result<T> result)
        {
            var error = new
            {
                contractVersion = "1.0",
                success = false,
                error = new
                {
                    code = result.ErrorCode ?? "HOST_INTERNAL_ERROR",
                    message = result.Error,
                    details = result.ErrorDetails ?? Array.Empty<string>()
                }
            };
            return JsonContent(JsonSerializer.Serialize(error));
        }

        private ContentResult JsonContent(string json)
            => Content(json, "application/json");
    }
}
