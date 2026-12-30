namespace NX_lims_Softlines_Command_System.src.Application.Contract.DTOs.YarnCountContext;

/// <summary>纱支历史报告文件元信息（GET /api/YarnCountReport/reports 列表项）</summary>
public class YarnCountReportFileMeta
{
    /// <summary>文件名（含 .docx），下载/删除接口的标识</summary>
    public string FileName { get; set; } = string.Empty;

    /// <summary>报告号（文件名中去掉末尾时间戳段）</summary>
    public string ReportNumber { get; set; } = string.Empty;

    /// <summary>文件大小（字节）</summary>
    public long SizeBytes { get; set; }

    /// <summary>生成时间（文件名时间戳解析，解析失败回退文件修改时间）</summary>
    public DateTime GeneratedAt { get; set; }
}
