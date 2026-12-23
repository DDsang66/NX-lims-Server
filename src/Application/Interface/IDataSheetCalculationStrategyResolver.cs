using NX_lims_Softlines_Command_System.src.Application.Contract.DTOs.DataSheetConetxt;
using NX_lims_Softlines_Command_System.src.Domain.Share.DependencyInject;
using Template = NX_lims_Softlines_Command_System.src.Domain.Aggregeates.TemplateContext.Template;

namespace NX_lims_Softlines_Command_System.src.Application.Interface
{
    /// <summary>
    /// 根据数据单上下文与模板解析应使用的计算方案。
    /// </summary>
    public interface IDataSheetCalculationStrategyResolver : IScopedDependency
    {
        /// <summary>
        /// 解析唯一命中的最高优先级方案；无命中或同级多命中时抛出异常。
        /// </summary>
        IDataSheetCalculationStrategy Resolve(DataSheetCalculationContext context, Template? template);
    }
}
