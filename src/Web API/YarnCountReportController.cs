using Microsoft.AspNetCore.Mvc;
using NX_lims_Softlines_Command_System.src.Application.Contract.DTOs;
using NX_lims_Softlines_Command_System.src.Application.Contract.DTOs.YarnCountContext;
using NX_lims_Softlines_Command_System.src.Application.Interface.YarnCountContext;
using NX_lims_Softlines_Command_System.src.Domain.Share;

namespace NX_lims_Softlines_Command_System.src.Web_API;

/// <summary>纱支(Yarn Count)报告 API — 生成 docx / 下载 / 历史列表与删除</summary>
[ApiController]
[Route("api/[Controller]")]
public class YarnCountReportController : ControllerBase
{
    private readonly IYarnCountReportService _reportService;
    private readonly IYarnCountReportFileStore _reportStore;

    public YarnCountReportController(IYarnCountReportService reportService, IYarnCountReportFileStore reportStore)
    {
        _reportService = reportService;
        _reportStore = reportStore;
    }

    /// <summary>生成纱支报告 docx</summary>
    [HttpPost("report")]
    public Result<DocxUrlResponseDto> Generate([FromBody] YarnCountReportRequestDto dto)
        => _reportService.Generate(dto);

    /// <summary>历史报告列表（扫描 SaveDocx 根目录 + YarnCount* 月度目录）</summary>
    [HttpGet("reports")]
    public Result<List<YarnCountReportFileMeta>> ListReports([FromQuery] string? keyword)
        => Result<List<YarnCountReportFileMeta>>.Ok(_reportStore.ListReports(keyword));

    /// <summary>删除指定历史报告文件（前端二次确认，物理删除不可恢复）</summary>
    [HttpDelete("reports/{fileName}")]
    public Result<bool> DeleteReport(string fileName)
        => _reportStore.DeleteReport(fileName)
            ? Result<bool>.Ok(true)
            : Result<bool>.Fail("报告文件不存在或不可删除");

    /// <summary>下载生成的 docx</summary>
    [HttpGet("{fileName}/download")]
    public IActionResult Download(string fileName)
    {
        string? filePath = _reportStore.ResolvePath(fileName);
        if (filePath == null)
            return NotFound(new { success = false, message = "文件不存在" });

        return PhysicalFile(
            filePath,
            "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
            fileDownloadName: fileName,
            enableRangeProcessing: true
        );
    }
}
