using NX_lims_Softlines_Command_System.src.Application.Contract.DTOs.MmtContext;
using NX_lims_Softlines_Command_System.src.Domain.Share.DependencyInject;

namespace NX_lims_Softlines_Command_System.src.Application.Interface.MmtContext;

/// <summary>
/// MMT 报告 docx 填充引擎 — 不透明接口, 不暴露 OpenXml 类型。
/// 按表序/行序坐标填充 PHY_AATCC195.docx（模板无书签）, 结构不符直接抛异常, 不静默出歪表。
/// 通过 IScopedDependency 自动注册。
/// </summary>
public interface IMmtDocxEngine : IScopedDependency
{
    /// <summary>
    /// 填充一份 MMT（AATCC 195）报告: 标题表报告号 + 结果表十行数值/评级 + 页眉报告号/日期 +
    /// 页脚温湿度 + 结果表与评级表之间的评级柱状图。模板文件必须已复制到报告目录（就地填充）。
    /// </summary>
    void FillReport(string filePath, MmtReportFillModel model);
}
