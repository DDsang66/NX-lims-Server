using Microsoft.AspNetCore.Mvc;
using NX_lims_Softlines_Command_System.src.Application.Contract.DTOs;
using NX_lims_Softlines_Command_System.src.Application.Contract.DTOs.MmtContext;
using NX_lims_Softlines_Command_System.src.Application.Interface;
using NX_lims_Softlines_Command_System.src.Application.Interface.MmtContext;
using NX_lims_Softlines_Command_System.src.Domain.Contract.Util;
using NX_lims_Softlines_Command_System.src.Domain.Share;

namespace NX_lims_Softlines_Command_System.src.Web_API;

/// <summary>
/// MMT（液态水分管理仪, DR290MMT / DR290MC）API — /api/Mmt。
/// 控制器只做路由与委托；失败也返回 HTTP 200 + isSuccess:false（全仓约定）。
/// </summary>
[ApiController]
[Route("api/[Controller]")]
public class MmtController : ControllerBase
{
    private readonly IMmtTestAppService _testService;
    private readonly IMmtCalibrationAppService _calibrationService;
    private readonly IMmtReportService _reportService;
    private readonly IReportFileStore _reportStore;

    public MmtController(
        IMmtTestAppService testService,
        IMmtCalibrationAppService calibrationService,
        IMmtReportService reportService,
        IReportFileStore reportStore)
    {
        _testService = testService;
        _calibrationService = calibrationService;
        _reportService = reportService;
        _reportStore = reportStore;
    }

    // ============ 计算（不落库） ============

    /// <summary>原始曲线 → 逐试样 10 项指标（测试结束或实时刷新结果表用）。</summary>
    [HttpPost("compute")]
    public Task<Result<MmtComputeResultDto>> Compute([FromBody] MmtComputeRequestDto dto, CancellationToken ct)
        => _testService.ComputeAsync(dto, ct);

    // ============ 记录 ============

    /// <summary>保存一次测试（头 + 试样 + 曲线，同一事务）。</summary>
    [HttpPost("records")]
    public Task<Result<MmtRecordDetailDto>> Save([FromBody] MmtSaveRecordRequestDto dto, CancellationToken ct)
        => _testService.SaveAsync(dto, ct);

    /// <summary>分页列表（关键字匹配记录名 / 布料 / 样品号）。</summary>
    [HttpGet("records")]
    public Task<Result<PagedResult<MmtRecordListItemDto>>> GetRecords(
        [FromQuery] string? keyword,
        [FromQuery] int pageNum = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
        => _testService.GetPagedAsync(keyword, pageNum, pageSize, ct);

    /// <summary>详情：试样 + 现算统计行 + 评级。</summary>
    [HttpGet("records/{id:guid}")]
    public Task<Result<MmtRecordDetailDto>> GetDetail(Guid id, CancellationToken ct)
        => _testService.GetDetailAsync(id, ct);

    /// <summary>曲线（可选按试样过滤、可选等间隔抽稀）。</summary>
    [HttpGet("records/{id:guid}/curve")]
    public Task<Result<List<MmtCurveDto>>> GetCurve(
        Guid id,
        [FromQuery] int? specimenNo,
        [FromQuery] int? maxPoints,
        CancellationToken ct)
        => _testService.GetCurveAsync(id, specimenNo, maxPoints, ct);

    /// <summary>硬删除（曲线 → 试样 → 记录头，不可恢复）。</summary>
    [HttpDelete("records/{id:guid}")]
    public Task<Result> Delete(Guid id, CancellationToken ct)
        => _testService.DeleteAsync(id, ct);

    // ============ 修正系数 ============

    /// <summary>读修正系数（校准对话框回显）。</summary>
    [HttpGet("config")]
    public Task<Result<MmtConfigDto>> GetConfig(CancellationToken ct)
        => _calibrationService.GetConfigAsync(ct);

    /// <summary>保存修正系数（只影响之后的新测试）。</summary>
    [HttpPut("config")]
    public Task<Result<MmtConfigDto>> SaveConfig([FromBody] MmtConfigSaveDto dto, CancellationToken ct)
        => _calibrationService.SaveConfigAsync(dto, ct);

    // ============ 校准指令 ============

    /// <summary>生成校准指令帧（speed / zero / channel / coefficient），由前端写串口。</summary>
    [HttpPost("calibrate")]
    public Result<MmtCalibrateResultDto> Calibrate([FromBody] MmtCalibrateRequestDto dto)
        => _calibrationService.BuildCalibrateCommand(dto);

    // ============ 报告 ============

    /// <summary>
    /// 生成一份 MMT 报告（模板按记录标准号选择: GB/T 21655.2 → PHY_GB21655.2.docx, 其余 → PHY_AATCC195.docx）。
    /// 只收记录 Id + 报告号：数值与评级由后端按记录重算, 不信前端显示值。
    /// </summary>
    [HttpPost("report")]
    public Task<Result<DocxUrlResponseDto>> GenerateReport(
        [FromBody] MmtReportRequestDto dto, CancellationToken ct)
        => _reportService.GenerateAsync(dto, ct);

    /// <summary>下载生成的报告文件（文件名由 GenerateReport 返回）。</summary>
    [HttpGet("reports/{fileName}")]
    public IActionResult DownloadReport(string fileName)
    {
        // 解析完整路径并做路径穿越校验，文件不存在返回 404
        var path = _reportStore.ResolvePath(fileName);
        if (path == null)
            return NotFound(new { success = false, message = "报告文件不存在" });

        return PhysicalFile(
            path,
            "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
            fileDownloadName: fileName,
            enableRangeProcessing: true
        );
    }
}
