using OdmNx.Host.Application.Contracts;

namespace OdmNx.Host.Application.Interfaces;

/// <summary>Host 配置全量导出服务端口（Cycle 1 迁移与备份能力）。</summary>
public interface IConfigurationExportService
{
    /// <summary>导出当前 Host 全量配置（主数据、绑定、策略、规则发布与可编辑源文档）。</summary>
    Task<Result<ConfigurationExportBundle>> ExportAsync(CancellationToken cancellationToken = default);
}
