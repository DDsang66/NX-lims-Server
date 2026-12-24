using NX_lims_Softlines_Command_System.src.Domain.Aggregeates.CheckListContext.ValueObj;
using OdmNx.ParamEngine.Core.Evaluation;

namespace NX_lims_Softlines_Command_System.src.Application.Service.ParamEngineAdapter
{
    /// <summary>
    /// 宿主侧分层执行计划：一层对应一次核心 <c>EvaluateAsync</c> 调用。
    /// 规则集选择、层级顺序与结果回流均由宿主决定，核心不感知层概念。
    /// </summary>
    /// <param name="LayerName">层名称（仅用于宿主日志/审计，不传给核心筛选规则）。</param>
    /// <param name="RuleSetVersion">本层使用的已发布规则集版本；null 表示 provider 的 active 版本。</param>
    /// <param name="TraceLevel">本层 Trace 级别。</param>
    /// <param name="MergeParametersIntoConditions">是否把本层生成参数合并进条件池，供后续层作为条件读取。</param>
    public sealed record ParamEngineLayerPlan(
        string LayerName,
        string? RuleSetVersion = null,
        EvaluationTraceLevel TraceLevel = EvaluationTraceLevel.Rules,
        bool MergeParametersIntoConditions = true);

    /// <summary>
    /// 单层核心计算结果的宿主侧封装，保留实际快照版本、生成参数与规则 Trace。
    /// </summary>
    public sealed record ParamEngineLayerEvaluation(
        string LayerName,
        string RuleSetVersion,
        IReadOnlyDictionary<string, object?> Parameters,
        IReadOnlyList<RuleMatchTrace> RuleTraces);

    /// <summary>
    /// 宿主分层编排的汇总结果：合并后的参数集、每层明细以及最后使用的规则集版本。
    /// </summary>
    public sealed record ParamEngineHostEvaluationResult(
        ParamSet ParamSet,
        IReadOnlyList<ParamEngineLayerEvaluation> Layers,
        string? LastRuleSetVersion);
}
