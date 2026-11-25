using NX_lims_Softlines_Command_System.src.Application.Contract.DTOs;
using NX_lims_Softlines_Command_System.src.Application.Contract.DTOs.MmtContext;
using NX_lims_Softlines_Command_System.src.Domain.Share;

namespace NX_lims_Softlines_Command_System.src.Application.Interface.MmtContext;

/// <summary>MMT 报告生成应用服务。</summary>
public interface IMmtReportService
{
    /// <summary>
    /// 按记录 Id 出一份 AATCC 195 报告（模板 PHY_AATCC195.docx）。
    /// 数值与评级一律从 IMmtTestAppService.GetDetailAsync 取, 与详情页同源同口径。
    /// </summary>
    Task<Result<DocxUrlResponseDto>> GenerateAsync(MmtReportRequestDto dto, CancellationToken ct);
}
