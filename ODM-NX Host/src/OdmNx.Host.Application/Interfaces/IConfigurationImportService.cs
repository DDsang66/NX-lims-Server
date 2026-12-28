using OdmNx.Host.Application.Contracts;

namespace OdmNx.Host.Application.Interfaces;

/// <summary>
/// 中性配置导入服务：接收 Host 中性配置数据，做严格 ID 规范化/冲突校验、
/// dry-run 预演、幂等导入与报告输出。Host 不感知旧数据库与外部业务类型。
/// </summary>
public interface IConfigurationImportService
{
    /// <summary>预演导入：只校验并生成报告，不写库。</summary>
    Task<Result<ConfigurationImportReport>> DryRunAsync(
        ConfigurationImportRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>执行导入：校验通过后在一个工作单元内写入；存在错误时不写任何数据。</summary>
    Task<Result<ConfigurationImportReport>> ApplyAsync(
        ConfigurationImportRequest request,
        CancellationToken cancellationToken = default);
}
