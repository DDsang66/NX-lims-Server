using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using OdmNx.Host.Application.Exchange;
using OdmNx.Host.Application.Interfaces;

namespace NX_lims_Softlines_Command_System.src.Web_API.OdmNx
{
    /// <summary>
    /// Host Exchange 协议的旧 Web HTTP 入口：供外部调用方/实际业务用例通过 JSON 交换数据。
    /// 使用 Host Exchange/InputContract 编解码器做版本与格式校验。
    /// </summary>
    [ApiController]
    [Route("api/odm-nx")]
    public sealed class OdmNxEvaluationController : ControllerBase
    {
        private readonly IEvaluationRunService _runService;
        private readonly IEvaluationBatchService _batchService;
        private readonly IEvaluationInputContractService _inputContractService;
        private readonly IRuntimeInputContractService _runtimeInputContractService;
        private readonly IEvaluationOrchestrator _orchestrator;

        public OdmNxEvaluationController(
            IEvaluationRunService runService,
            IEvaluationBatchService batchService,
            IEvaluationInputContractService inputContractService,
            IRuntimeInputContractService runtimeInputContractService,
            IEvaluationOrchestrator orchestrator)
        {
            _runService = runService ?? throw new ArgumentNullException(nameof(runService));
            _batchService = batchService ?? throw new ArgumentNullException(nameof(batchService));
            _inputContractService = inputContractService ?? throw new ArgumentNullException(nameof(inputContractService));
            _runtimeInputContractService = runtimeInputContractService ?? throw new ArgumentNullException(nameof(runtimeInputContractService));
            _orchestrator = orchestrator ?? throw new ArgumentNullException(nameof(orchestrator));
        }

        /// <summary>执行一次 Exchange v1 求值。</summary>
        [HttpPost("evaluation/run")]
        public async Task<IActionResult> RunAsync([FromBody] JsonElement body, CancellationToken ct)
        {
            var request = EvaluationExchangeJson.DeserializeRequest(body.GetRawText());
            if (request.IsFailure)
                return JsonContent(EvaluationExchangeJson.SerializeError(request.Error!));

            var result = await _runService.EvaluateAndStoreAsync(request.Value!, ct);
            if (result.IsFailure)
                return JsonContent(EvaluationExchangeJson.SerializeError(result.Error!));

            return JsonContent(EvaluationExchangeJson.SerializeSuccess(result.Value!));
        }

        /// <summary>执行一批独立的 Exchange v1 求值。</summary>
        [HttpPost("evaluation/batch")]
        public async Task<IActionResult> BatchAsync([FromBody] JsonElement body, CancellationToken ct)
        {
            var request = EvaluationBatchJson.DeserializeRequest(body.GetRawText());
            if (request.IsFailure)
                return JsonContent(EvaluationBatchJson.SerializeError(request.Error!));

            var result = await _batchService.EvaluateAsync(request.Value!, ct);
            if (result.IsFailure)
                return JsonContent(EvaluationBatchJson.SerializeError(result.Error!));

            return JsonContent(EvaluationBatchJson.SerializeSuccess(result.Value!));
        }

        /// <summary>查询输入契约（外部调用方需要提供的 Condition Context 字段）。</summary>
        [HttpPost("input-contract")]
        public async Task<IActionResult> InputContractAsync([FromBody] JsonElement body, CancellationToken ct)
        {
            var request = EvaluationInputContractJson.DeserializeRequest(body.GetRawText());
            if (request.IsFailure)
                return JsonContent(EvaluationInputContractJson.SerializeError(request.Error!));

            var result = await _inputContractService.GetAsync(request.Value!, ct);
            if (result.IsFailure)
                return JsonContent(EvaluationInputContractJson.SerializeError(result.Error!));

            return JsonContent(EvaluationInputContractJson.SerializeSuccess(result.Value!));
        }

        /// <summary>运行时输入契约：只读试算套餐/控制层/需求组，返回当前待填写的字段与待选择项。</summary>
        [HttpPost("input-contract/runtime")]
        public async Task<IActionResult> RuntimeInputContractAsync([FromBody] JsonElement body, CancellationToken ct)
        {
            var request = RuntimeInputContractJson.DeserializeRequest(body.GetRawText());
            if (request.IsFailure)
                return JsonContent(RuntimeInputContractJson.SerializeError(request.Error!));

            var result = await _runtimeInputContractService.GetAsync(request.Value!, ct);
            if (result.IsFailure)
                return JsonContent(RuntimeInputContractJson.SerializeError(result.Error!));

            return JsonContent(RuntimeInputContractJson.SerializeSuccess(result.Value!));
        }

        /// <summary>模拟编排（plan-only）：只返回套餐/适用性/计划/控制输出，不执行普通层、不写运行记录。</summary>
        [HttpPost("evaluation/plan")]
        public async Task<IActionResult> PlanAsync([FromBody] JsonElement body, CancellationToken ct)
        {
            var request = EvaluationExchangeJson.DeserializeRequest(body.GetRawText());
            if (request.IsFailure)
                return JsonContent(EvaluationExchangeJson.SerializeError(request.Error!));

            var result = await _orchestrator.PreviewPlanAsync(request.Value!, ct);
            if (result.IsFailure)
                return JsonContent(EvaluationExchangeJson.SerializeError(result.Error!));

            var envelope = new
            {
                contractVersion = HostEvaluationExchangeContract.CurrentVersion,
                success = true,
                data = result.Value!
            };
            return JsonContent(JsonSerializer.Serialize(envelope, EvaluationExchangeJson.Options));
        }

        private ContentResult JsonContent(string json)
            => Content(json, "application/json");
    }
}
