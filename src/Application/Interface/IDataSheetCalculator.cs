using NX_lims_Softlines_Command_System.src.Application.Contract.DTOs.DataSheetConetxt;
using NX_lims_Softlines_Command_System.src.Domain.Share.DependencyInject;

namespace NX_lims_Softlines_Command_System.src.Application.Interface
{
    /// <summary>
    /// 数据单 docx 自动计算器。
    /// 实现方读取并直接修改传入的 docx 文件（服务层提供的临时副本）；
    /// 成功返回即视为计算完成，抛出异常则本次计算失败且原文件不会被替换。
    /// </summary>
    public interface IDataSheetCalculator : IScopedDependency
    {
        /// <summary>
        /// 对指定 docx 文件执行自动计算，并把结果写回同一文件。
        /// </summary>
        /// <param name="filePath">待计算 docx 的物理路径（临时副本，计算成功后由服务层替换原文件）。</param>
        /// <param name="context">数据单上下文，用于按检测项/报告号选择计算规则。</param>
        /// <param name="ct">取消令牌。</param>
        Task CalculateAsync(string filePath, DataSheetCalculationContext context, CancellationToken ct);
    }
}
