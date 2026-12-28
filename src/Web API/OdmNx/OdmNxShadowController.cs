using Microsoft.AspNetCore.Mvc;
using NX_lims_Softlines_Command_System.src.Application.Contract.DTOs.OdmNxConfiguration;
using NX_lims_Softlines_Command_System.src.Application.Interface;
using NX_lims_Softlines_Command_System.src.Domain.Share;

namespace NX_lims_Softlines_Command_System.src.Web_API.OdmNx
{
    /// <summary>P8-11 中性影子对比 API：旧 ParamSet 快照 vs 新 Host Exchange 结果。</summary>
    [ApiController]
    [Route("api/odm-nx/shadow")]
    public sealed class OdmNxShadowController : ControllerBase
    {
        private readonly IOdmNxShadowComparisonPort _comparison;

        public OdmNxShadowController(IOdmNxShadowComparisonPort comparison)
        {
            _comparison = comparison ?? throw new ArgumentNullException(nameof(comparison));
        }

        /// <summary>接收旧链路参数快照（及可选来源提示）与新 Host Exchange 成功响应 JSON，返回分类差异报告。</summary>
        [HttpPost("compare")]
        public Task<Result<OdmNxShadowComparisonReportView>> CompareAsync(
            [FromBody] OdmNxShadowComparisonRequest request,
            CancellationToken ct)
            => _comparison.CompareAsync(request, ct);
    }
}
