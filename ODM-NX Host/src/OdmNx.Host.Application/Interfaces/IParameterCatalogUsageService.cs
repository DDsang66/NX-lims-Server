using OdmNx.Host.Application.Contracts;

namespace OdmNx.Host.Application.Interfaces;

/// <summary>
/// 参数目录用途只读查询端口：按配置引用关系派生参数字段角色（输入/产出/需求/策略产出等）。
/// 不修改 ParamDefinition，不改变运行期求值语义。
/// </summary>
public interface IParameterCatalogUsageService
{
    /// <summary>查询参数目录用途视图（按参数名/状态/角色过滤）。</summary>
    Task<Result<ParameterCatalogUsageDto>> GetOverviewAsync(
        ParameterCatalogUsageQuery? query = null,
        CancellationToken cancellationToken = default);
}
