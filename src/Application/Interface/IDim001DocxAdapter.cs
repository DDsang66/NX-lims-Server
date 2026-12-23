using NX_lims_Softlines_Command_System.src.Domain.Contract.Util;
using NX_lims_Softlines_Command_System.src.Domain.Share.DependencyInject;

namespace NX_lims_Softlines_Command_System.src.Application.Interface
{
    /// <summary>
    /// DIM_001 数据单 docx 读写适配器（只做表格定位与读写，不做业务公式）。
    /// </summary>
    public interface IDim001DocxAdapter : IScopedDependency
    {
        /// <summary>
        /// 读取所有样本块的原始测量值（按文档中样本块顺序编号 1..N）。
        /// </summary>
        IReadOnlyList<Dim001SampleInput> ReadInputs(string filePath, CancellationToken ct);

        /// <summary>
        /// 将计算结果写回明细表的 Shrinkage / Average 单元格与汇总表结果区。
        /// </summary>
        void WriteResults(string filePath, IReadOnlyList<Dim001SampleResult> results, CancellationToken ct);
    }
}
