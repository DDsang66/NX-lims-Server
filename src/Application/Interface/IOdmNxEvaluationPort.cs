using NX_lims_Softlines_Command_System.src.Domain.Aggregeates.CheckListContext;
using NX_lims_Softlines_Command_System.src.Domain.Aggregeates.CheckListContext.ValueObj;
using NX_lims_Softlines_Command_System.src.Domain.Aggregeates.ParamEngineContext.ConditionPoolContext;
using NX_lims_Softlines_Command_System.src.Domain.Share;

namespace NX_lims_Softlines_Command_System.src.Application.Interface
{
    /// <summary>
    /// 旧宿主参数求值端口：方法签名只出现旧宿主类型，旧业务代码通过该端口接入 ODM-NX Host，
    /// 不感知 Host/Core 类型；后续从进程内调用切到 HTTP 时端口保持不变。
    /// </summary>
    public interface IOdmNxEvaluationPort
    {
        /// <summary>
        /// 基于旧 CheckListItem + ConditionPool 执行一次求值，返回生成后的 ParamSet。
        /// <paramref name="initialParamSet"/> 可选，提供时作为结果基础值参与合并。
        /// </summary>
        Task<Result<ParamSet>> EvaluateAsync(
            CheckListItem checkListItem,
            ConditionPool conditionPool,
            ParamSet? initialParamSet = null,
            CancellationToken cancellationToken = default);
    }
}
