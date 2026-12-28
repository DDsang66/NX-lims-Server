using NX_lims_Softlines_Command_System.src.Domain.Aggregeates.CheckListContext;
using NX_lims_Softlines_Command_System.src.Domain.Aggregeates.ParamEngineContext.ConditionPoolContext;
using NX_lims_Softlines_Command_System.src.Domain.Aggregeates.CheckListContext.ValueObj;
using NX_lims_Softlines_Command_System.src.Domain.Share;

namespace NX_lims_Softlines_Command_System.src.Application.Interface
{
    /// <summary>
    /// 旧业务参数生成路由：根据配置在旧引擎 / ODM-NX Host / 影子双跑之间选择。
    /// 旧业务只调用本接口，不直接感知 Host 类型。
    /// </summary>
    public interface IOdmNxCheckListEvaluationRouter
    {
        /// <summary>当前生效的路由模式（Legacy / Host / Shadow）。</summary>
        string Mode { get; }

        /// <summary>为 CheckListItem 生成参数；模式决定实际执行链路。</summary>
        Task<Result<ParamSet>> GenerateForCheckListItemAsync(
            CheckListItem checkListItem,
            ConditionPool pool,
            CancellationToken ct);
    }
}
