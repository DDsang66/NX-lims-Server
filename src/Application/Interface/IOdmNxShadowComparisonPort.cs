using NX_lims_Softlines_Command_System.src.Application.Contract.DTOs.OdmNxConfiguration;
using NX_lims_Softlines_Command_System.src.Domain.Share;

namespace NX_lims_Softlines_Command_System.src.Application.Interface
{
    /// <summary>P8-11 中性影子对比端口（旧 ParamSet 快照 vs 新 Host Exchange 结果）。</summary>
    public interface IOdmNxShadowComparisonPort
    {
        Task<Result<OdmNxShadowComparisonReportView>> CompareAsync(
            OdmNxShadowComparisonRequest request,
            CancellationToken ct = default);
    }
}
