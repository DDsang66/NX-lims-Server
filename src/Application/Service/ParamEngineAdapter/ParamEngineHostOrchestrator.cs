using Microsoft.Extensions.Logging;
using NX_lims_Softlines_Command_System.src.Application.Interface;
using NX_lims_Softlines_Command_System.src.Domain.Aggregeates.CheckListContext;
using NX_lims_Softlines_Command_System.src.Domain.Aggregeates.CheckListContext.ValueObj;
using NX_lims_Softlines_Command_System.src.Domain.Aggregeates.ParamEngineContext.ConditionPoolContext;
using NX_lims_Softlines_Command_System.src.Domain.Share;
using NX_lims_Softlines_Command_System.src.Domain.Share.DependencyInject;
using OdmNx.ParamEngine.Application.Contracts;
using OdmNx.ParamEngine.Application.Evaluation;
using OdmNx.ParamEngine.Core.Evaluation;
using OdmNx.ParamEngine.Core.Validation;

namespace NX_lims_Softlines_Command_System.src.Application.Service.ParamEngineAdapter
{
    /// <summary>
    /// 宿主分层编排适配器：
    /// 1. 将 CheckListItem / ConditionPool 映射为 ODM-NX 请求；
    /// 2. 按调用方给定的层顺序调用 <see cref="IParamEngineRuntime"/>；
    /// 3. 合并参数到 ParamSet，并按层计划把参数回流到条件池，支持多轮/分层推导；
    /// 4. 将核心协议异常映射为宿主 <see cref="Result{T}"/> 错误码。
    /// </summary>
    public sealed class ParamEngineHostOrchestrator : IParamEngineHostOrchestrator, IScopedDependency
    {
        private readonly IParamEngineRuntime _runtime;
        private readonly ILogger<ParamEngineHostOrchestrator> _logger;

        /// <summary>
        /// 注入核心运行时与宿主日志记录器。
        /// </summary>
        public ParamEngineHostOrchestrator(
            IParamEngineRuntime runtime,
            ILogger<ParamEngineHostOrchestrator> logger)
        {
            _runtime = runtime ?? throw new ArgumentNullException(nameof(runtime));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        /// <summary>
        /// 按层计划顺序执行核心计算，并汇总参数与 Trace。
        /// 任一层失败时立即停止并返回带协议错误码的 <see cref="Result{T}"/>。
        /// </summary>
        public async Task<Result<ParamEngineHostEvaluationResult>> EvaluateLayersAsync(
            CheckListItem checkListItem,
            ConditionPool pool,
            IEnumerable<ParamEngineLayerPlan> layers,
            CancellationToken ct)
        {
            if (checkListItem == null)
                return Result<ParamEngineHostEvaluationResult>.Fail(
                    "CheckListItem is required.",
                    ParamEngineErrorCodes.RequestInvalid);
            if (pool == null)
                return Result<ParamEngineHostEvaluationResult>.Fail(
                    "ConditionPool is required.",
                    ParamEngineErrorCodes.RequestInvalid);
            if (layers == null)
                return Result<ParamEngineHostEvaluationResult>.Fail(
                    "Layer plans are required.",
                    ParamEngineErrorCodes.RequestInvalid);

            var plans = layers.ToList();
            if (plans.Count == 0)
                return Result<ParamEngineHostEvaluationResult>.Fail(
                    "At least one layer plan is required.",
                    ParamEngineErrorCodes.RequestInvalid);

            var paramSet = new ParamSet();
            var layerResults = new List<ParamEngineLayerEvaluation>(plans.Count);
            string? lastRuleSetVersion = null;

            foreach (var plan in plans)
            {
                if (plan == null)
                    return Result<ParamEngineHostEvaluationResult>.Fail(
                        "Layer plan must not be null.",
                        ParamEngineErrorCodes.RequestInvalid);

                var request = ParamEngineHostMappers.CreateRequest(checkListItem, pool, plan);
                try
                {
                    var result = await _runtime.EvaluateAsync(request, ct);

                    lastRuleSetVersion = result.RuleSetVersion;
                    ParamEngineHostMappers.MergeIntoParamSet(paramSet, result.Parameters);
                    if (plan.MergeParametersIntoConditions)
                        ParamEngineHostMappers.MergeParametersIntoConditions(pool, result.Parameters);

                    layerResults.Add(new ParamEngineLayerEvaluation(
                        plan.LayerName,
                        result.RuleSetVersion,
                        result.Parameters,
                        result.RuleTraces));

                    _logger.LogInformation(
                        "ParamEngine layer {Layer} finished with rule set {RuleSetVersion}, generated {ParameterCount} parameter(s).",
                        plan.LayerName,
                        result.RuleSetVersion,
                        result.Parameters.Count);
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    throw;
                }
                catch (RuleSetNotFoundException ex)
                {
                    _logger.LogWarning(
                        ex,
                        "ParamEngine layer {Layer} could not find rule set {RequestedVersion}.",
                        plan.LayerName,
                        ex.RequestedVersion);
                    return Result<ParamEngineHostEvaluationResult>.Fail(
                        ex.Message,
                        ParamEngineErrorCodes.RuleSetNotFound);
                }
                catch (RuleSetValidationException ex)
                {
                    _logger.LogWarning(
                        ex,
                        "ParamEngine layer {Layer} rule set validation failed.",
                        plan.LayerName);
                    var details = ex.Result.Issues
                        .Select(issue => $"[{issue.Code}] {issue.Message}")
                        .ToList();
                    return Result<ParamEngineHostEvaluationResult>.Fail(
                        ex.Message,
                        ParamEngineErrorCodes.RuleSetValidationFailed,
                        details);
                }
                catch (ArgumentException ex)
                {
                    _logger.LogWarning(
                        ex,
                        "ParamEngine layer {Layer} received an invalid request.",
                        plan.LayerName);
                    return Result<ParamEngineHostEvaluationResult>.Fail(
                        ex.Message,
                        ParamEngineErrorCodes.RequestInvalid);
                }
                catch (Exception ex)
                {
                    _logger.LogError(
                        ex,
                        "ParamEngine layer {Layer} evaluation failed unexpectedly.",
                        plan.LayerName);
                    return Result<ParamEngineHostEvaluationResult>.Fail(
                        "ParamEngine evaluation failed unexpectedly.",
                        ParamEngineErrorCodes.EvaluationFailed);
                }
            }

            return Result<ParamEngineHostEvaluationResult>.Ok(
                new ParamEngineHostEvaluationResult(paramSet, layerResults, lastRuleSetVersion));
        }
    }
}
