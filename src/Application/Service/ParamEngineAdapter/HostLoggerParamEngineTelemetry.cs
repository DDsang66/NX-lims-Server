using Microsoft.Extensions.Logging;
using OdmNx.ParamEngine.Core.Abstractions;

namespace NX_lims_Softlines_Command_System.src.Application.Service.ParamEngineAdapter
{
    /// <summary>
    /// 宿主日志桥接：把核心 Telemetry 端口事件写入 NX-lims 的 ILogger，
    /// 使核心保持零日志框架依赖，同时宿主仍可观测规则命中与失败。
    /// </summary>
    public sealed class HostLoggerParamEngineTelemetry : IParamEngineTelemetry
    {
        private readonly ILogger<HostLoggerParamEngineTelemetry> _logger;

        /// <summary>
        /// 注入宿主日志记录器。
        /// </summary>
        public HostLoggerParamEngineTelemetry(ILogger<HostLoggerParamEngineTelemetry> logger)
        {
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        /// <summary>
        /// 记录核心规则评估事件；高频调用使用 Debug 级别避免日志膨胀。
        /// </summary>
        public void RuleEvaluated(string ruleId, bool matched)
        {
            _logger.LogDebug(
                "ParamEngine rule evaluated. RuleId={RuleId}, Matched={Matched}",
                ruleId,
                matched);
        }

        /// <summary>
        /// 记录核心规则执行异常，供宿主错误监控与排查。
        /// </summary>
        public void RuleFailed(string ruleId, Exception exception)
        {
            _logger.LogError(
                exception,
                "ParamEngine rule execution failed. RuleId={RuleId}",
                ruleId);
        }
    }
}
