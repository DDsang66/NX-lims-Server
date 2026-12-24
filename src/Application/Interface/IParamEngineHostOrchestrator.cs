using NX_lims_Softlines_Command_System.src.Application.Service.ParamEngineAdapter;
using NX_lims_Softlines_Command_System.src.Domain.Aggregeates.CheckListContext;
using NX_lims_Softlines_Command_System.src.Domain.Aggregeates.ParamEngineContext.ConditionPoolContext;
using NX_lims_Softlines_Command_System.src.Domain.Share;

namespace NX_lims_Softlines_Command_System.src.Application.Interface
{
    /// <summary>
    /// 宿主侧参数引擎编排端口：负责把 NX-lims 聚合映射为核心请求、按宿主层级顺序调用核心，
    /// 并把每层结果合并回 ParamSet 与条件池（多轮回流）。
    /// </summary>
    public interface IParamEngineHostOrchestrator
    {
        /// <summary>
        /// 按给定层计划顺序执行核心计算；每层返回参数合并到结果 ParamSet，
        /// 并按计划选择是否合并回条件池供后续层读取。
        /// </summary>
        Task<Result<ParamEngineHostEvaluationResult>> EvaluateLayersAsync(
            CheckListItem checkListItem,
            ConditionPool pool,
            IEnumerable<ParamEngineLayerPlan> layers,
            CancellationToken ct);
    }
}
