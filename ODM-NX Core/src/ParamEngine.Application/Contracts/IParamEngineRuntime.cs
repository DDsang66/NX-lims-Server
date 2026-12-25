using OdmNx.ParamEngine.Core.Evaluation;

namespace OdmNx.ParamEngine.Application.Contracts;

/// <summary>
/// Primary use-case entry point exposed to ODM / NX-lims adapters.
/// </summary>
public interface IParamEngineRuntime
{
    /// <summary>
    /// 根据条件请求执行当前/指定版本的规则集，返回生成的参数和规则命中轨迹。
    /// 说明：当前版本的规则集是指在 ParamEngine 中最新发布的规则集版本。
    /// 说明：计算产出为当前request对应项目、Method、sample的测试条件参数集
    /// </summary>
    Task<ParamEvaluationResult> EvaluateAsync(
        ParamEvaluationRequest request,
        CancellationToken cancellationToken = default);
}
