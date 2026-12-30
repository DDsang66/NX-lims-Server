using NX_lims_Softlines_Command_System.src.Application.Contract.DTOs.YarnCountContext;
using NX_lims_Softlines_Command_System.src.Domain.Share.DependencyInject;

namespace NX_lims_Softlines_Command_System.src.Application.Interface.YarnCountContext;

/// <summary>
/// 纱支报告 DOCX 文件存储接口。
/// 报告存 wwwroot/DocxModel/SaveDocx/YarnCount{yyyyMM}/，文件名 = {报告号}_{yyMMddHHmmss}_PHY_YarnCount.docx。
/// 前端「历史记录」卡片由 ListReports / ResolvePath / DeleteReport 支撑。
/// </summary>
public interface IYarnCountReportFileStore : IScopedDependency
{
    /// <summary>列出历史报告（按生成时间倒序）；keyword 非空时按报告号子串筛选</summary>
    List<YarnCountReportFileMeta> ListReports(string? keyword);

    /// <summary>由文件名解析完整路径；非法文件名 / 非纱支报告 / 文件不存在返回 null</summary>
    string? ResolvePath(string fileName);

    /// <summary>删除一份历史报告文件；非法文件名 / 非纱支报告 / 文件不存在返回 false</summary>
    bool DeleteReport(string fileName);
}
