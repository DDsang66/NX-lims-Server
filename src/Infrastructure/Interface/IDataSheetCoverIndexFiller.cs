using NX_lims_Softlines_Command_System.src.Domain.Share.DependencyInject;

namespace NX_lims_Softlines_Command_System.src.Infrastructure.Interface
{
    /// <summary>
    /// 在合并后的汇总 docx 中填写 DataSheet_Cover 封面的单号/日期，
    /// 并按合并进去的 datasheet 动态生成第二页 Index 目录。
    /// </summary>
    public interface IDataSheetCoverIndexFiller : IScopedDependency
    {
        /// <summary>
        /// 填写封面与目录。
        /// </summary>
        /// <param name="mergedDocxPath">已合并完成的 docx 输出路径（原地修改）。</param>
        /// <param name="reportNumber">封面的 ReportNumber。</param>
        /// <param name="date">封面日期（按 yyyy-MM-dd 输出）。</param>
        /// <param name="sourceDocxPaths">按合并顺序排列的子文档路径，用于提取目录标题。</param>
        void Fill(
            string mergedDocxPath,
            string reportNumber,
            DateTime date,
            IReadOnlyList<string> sourceDocxPaths);
    }
}
