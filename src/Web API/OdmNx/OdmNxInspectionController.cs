using Microsoft.AspNetCore.Mvc;
using NX_lims_Softlines_Command_System.src.Application.Contract.DTOs.OdmNxConfiguration;
using NX_lims_Softlines_Command_System.src.Application.Interface;
using NX_lims_Softlines_Command_System.src.Domain.Share;

namespace NX_lims_Softlines_Command_System.src.Web_API.OdmNx
{
    /// <summary>配置检查 API：引用反查（停用/归档前安全检查）。</summary>
    [ApiController]
    [Route("api/odm-nx/config")]
    public sealed class OdmNxInspectionController : ControllerBase
    {
        private readonly IOdmNxConfigurationQueryPort _query;

        public OdmNxInspectionController(IOdmNxConfigurationQueryPort query)
        {
            _query = query ?? throw new ArgumentNullException(nameof(query));
        }

        /// <summary>查询参数/测试项/标准/标准族/ProcedureProfile/买家/发布快照/规则集引用被哪些配置使用。</summary>
        [HttpGet("references")]
        public Task<Result<OdmNxReferenceUsageView>> FindReferencesAsync(
            [FromQuery] string resourceType,
            [FromQuery] string key,
            CancellationToken ct)
            => _query.FindReferencesAsync(new OdmNxReferenceLookupRequest(resourceType, key), ct);

        /// <summary>导出 Host 全量配置为可读 JSON 字符串（可用于备份/迁移/ODM 初始化核对）。</summary>
        [HttpGet("export")]
        public Task<Result<OdmNxConfigurationExportView>> ExportConfigurationAsync(CancellationToken ct)
            => _query.ExportConfigurationAsync(ct);

        /// <summary>参数目录用途视图（输入字段/产出参数/需求项/策略产出等只读角色）。</summary>
        [HttpGet("param-definitions/usage")]
        public Task<Result<OdmNxParameterCatalogUsageView>> GetParameterCatalogUsageAsync(
            [FromQuery] string? keyword,
            [FromQuery] string? status,
            [FromQuery] string? role,
            CancellationToken ct)
            => _query.GetParameterCatalogUsageAsync(
                new OdmNxParameterCatalogUsageQuery(keyword, status, role),
                ct);
    }
}
