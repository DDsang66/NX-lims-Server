using NX_lims_Softlines_Command_System.src.Application.Contract.DTOs.DataSheetConetxt;
using Template = NX_lims_Softlines_Command_System.src.Domain.Aggregeates.TemplateContext.Template;

namespace NX_lims_Softlines_Command_System.src.Application.Interface
{
    /// <summary>
    /// 单个数据单计算方案（策略）。
    /// 每个检测项 / 模板计算模式对应一个策略实现；纯公式在 Domain 层，docx 读写交给 Infrastructure 适配器。
    /// </summary>
    public interface IDataSheetCalculationStrategy
    {
        /// <summary>
        /// 方案标识（如 PassThrough / DIM_001），用于日志与错误信息。
        /// </summary>
        string Mode { get; }

        /// <summary>
        /// 命中优先级，数值越大越优先。兜底方案应使用最小优先级。
        /// </summary>
        int Priority { get; }

        /// <summary>
        /// 判断当前数据单是否应使用本方案。
        /// 可依据 context.TestItemId、context.TemplateUrl，或模板上的元数据（如 TemplateIndex / 未来的计算模式字段）。
        /// </summary>
        bool CanHandle(DataSheetCalculationContext context, Template? template);

        /// <summary>
        /// 对传入的 docx 临时副本执行计算并写回同一文件；失败直接抛异常。
        /// </summary>
        Task CalculateAsync(
            string filePath,
            DataSheetCalculationContext context,
            Template? template,
            CancellationToken ct);
    }
}
