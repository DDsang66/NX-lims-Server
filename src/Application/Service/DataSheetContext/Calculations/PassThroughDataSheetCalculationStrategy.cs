using NX_lims_Softlines_Command_System.src.Application.Contract.DTOs.DataSheetConetxt;
using NX_lims_Softlines_Command_System.src.Application.Interface;
using NX_lims_Softlines_Command_System.src.Domain.Share.DependencyInject;
using Template = NX_lims_Softlines_Command_System.src.Domain.Aggregeates.TemplateContext.Template;

namespace NX_lims_Softlines_Command_System.src.Application.Service.DataSheetContext.Calculations
{
    /// <summary>
    /// 占位计算方案：当前不做任何修改，仅让 Calculate 链路可端到端运行。
    /// 优先级为最小，后续任何具体计算方案（TestItemId / 模板计算模式匹配）都会优先于它。
    /// </summary>
    public class PassThroughDataSheetCalculationStrategy : IDataSheetCalculationStrategy, IScopedDependency
    {
        public string Mode => "PassThrough";

        public int Priority => int.MinValue;

        public bool CanHandle(DataSheetCalculationContext context, Template? template) => true;

        public Task CalculateAsync(
            string filePath,
            DataSheetCalculationContext context,
            Template? template,
            CancellationToken ct)
        {
            // TODO(计算): 这里是兜底占位，后续请新增具体策略（如 DIM001CalculationStrategy）并提高 Priority。
            return Task.CompletedTask;
        }
    }
}
