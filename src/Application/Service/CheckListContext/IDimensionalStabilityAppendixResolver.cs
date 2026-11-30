using NX_lims_Softlines_Command_System.src.Domain.Aggregeates.CheckListContext;
using NX_lims_Softlines_Command_System.src.Domain.Aggregeates.ParamEngineContext.ConditionPoolContext;
using NX_lims_Softlines_Command_System.src.Domain.Contract.Util;

namespace NX_lims_Softlines_Command_System.src.Application.Service.CheckListContext
{
    /// <summary>
    /// 为「Determination of Dimensional Stability Change in Washing」（TestItemId = DIM_001）
    /// 选择并准备洗后尺寸附表的填充内容。
    ///
    /// 之所以放在应用层而不是 Adapter：需要按 <c>ConditionPool</c> 的 State 条件决定保留哪张表，
    /// 并复用 datasheet 侧的领域计算（分包 / 按洗涤次数展开），这些都不是 Word 渲染职责。
    /// </summary>
    public interface IDimensionalStabilityAppendixResolver
    {
        /// <summary>
        /// 需要附加洗后尺寸表的检测项标识。调用方用它提前判断是否需要走本解析器。
        /// </summary>
        const string TargetTestItemId = "DIM_001";

        /// <summary>
        /// 解析洗后尺寸附表的书签映射。
        /// </summary>
        /// <param name="item">本次生成的检测项。</param>
        /// <param name="pool">该检测项命中的条件池，提供 <c>State</c> 条件。</param>
        /// <returns>
        /// 非 DIM_001 项返回 null（调用方据此跳过附表处理）；
        /// DIM_001 项返回保留/删除标记与书签字典。
        /// </returns>
        /// <exception cref="ArgumentNullException">任一参数为 null 时抛出。</exception>
        /// <exception cref="InvalidOperationException">
        /// 条件池缺少 <c>State</c>、State 取值无法识别，或展开数量超出模板附表容量时抛出。
        /// </exception>
        AppendixBookmarkResult? Resolve(CheckListItem item, ConditionPool pool);
    }
}
