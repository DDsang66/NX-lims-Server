using OdmNx.Host.Application.Contracts;

namespace OdmNx.Host.Application.Interfaces;

/// <summary>配置引用反查服务端口：停用/归档/修改前确认影响范围。</summary>
public interface IConfigurationReferenceQueryService
{
    /// <summary>查询目标参数/配置/规则集被哪些配置引用。</summary>
    Task<Result<ConfigurationReferenceUsageDto>> FindAsync(
        FindConfigurationReferencesCommand command,
        CancellationToken cancellationToken = default);
}
