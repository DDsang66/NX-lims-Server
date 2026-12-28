using NX_lims_Softlines_Command_System.src.Application.Contract.DTOs.OdmNxConfiguration;
using NX_lims_Softlines_Command_System.src.Domain.Share;

namespace NX_lims_Softlines_Command_System.src.Application.Interface
{
    /// <summary>旧 Web 外层 Shell 的配置检查端口：引用反查（停用/归档前影响评估）。</summary>
    public interface IOdmNxConfigurationQueryPort
    {
        Task<Result<OdmNxReferenceUsageView>> FindReferencesAsync(
            OdmNxReferenceLookupRequest request,
            CancellationToken ct = default);

        /// <summary>导出 Host 全量配置为可读中性 JSON（主数据、绑定、策略、规则发布与源文档）。</summary>
        Task<Result<OdmNxConfigurationExportView>> ExportConfigurationAsync(
            CancellationToken ct = default);

        /// <summary>参数目录用途只读视图：区分输入字段/产出参数/需求项/策略产出等角色。</summary>
        Task<Result<OdmNxParameterCatalogUsageView>> GetParameterCatalogUsageAsync(
            OdmNxParameterCatalogUsageQuery query,
            CancellationToken ct = default);
    }
}
