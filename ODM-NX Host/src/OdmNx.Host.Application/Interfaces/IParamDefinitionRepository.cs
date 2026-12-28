using OdmNx.Host.Domain.Aggregates.ParamDefinitions;
using OdmNx.Host.Domain.ValueObjects;

namespace OdmNx.Host.Application.Interfaces;

/// <summary>
/// 参数定义聚合仓储端口。
/// </summary>
public interface IParamDefinitionRepository : IRepository<ParamDefinition, ParamDefinitionId>
{
    /// <summary>
    /// 按参数名读取参数定义（忽略大小写）；不存在返回 null。
    /// </summary>
    Task<ParamDefinition?> GetByNameAsync(string paramName, CancellationToken cancellationToken = default);

    /// <summary>
    /// 判断参数名是否已存在（忽略大小写）。
    /// </summary>
    Task<bool> ExistsByNameAsync(string paramName, CancellationToken cancellationToken = default);

    /// <summary>读取全部参数定义（按参数名排序）。</summary>
    Task<IReadOnlyList<ParamDefinition>> ListAsync(CancellationToken cancellationToken = default);
}
