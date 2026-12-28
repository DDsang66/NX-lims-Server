using Microsoft.EntityFrameworkCore;
using OdmNx.Host.Application.Interfaces;
using OdmNx.Host.Domain.Aggregates.ParamDefinitions;
using OdmNx.Host.Domain.ValueObjects;
using OdmNx.Host.Infrastructure.Persistence;

namespace OdmNx.Host.Infrastructure.Repositories;

/// <summary>
/// 参数定义目录 EF 仓储实现。
/// </summary>
public sealed class ParamDefinitionRepository
    : EfRepositoryBase<ParamDefinition, ParamDefinitionId>, IParamDefinitionRepository
{
    /// <summary>注入宿主 DbContext。</summary>
    public ParamDefinitionRepository(HostDbContext dbContext)
        : base(dbContext)
    {
    }

    /// <summary>
    /// 按参数名读取参数定义（忽略大小写语义由值对象相等与数据库排序规则共同保证）。
    /// </summary>
    public async Task<ParamDefinition?> GetByNameAsync(
        string paramName,
        CancellationToken cancellationToken = default)
    {
        var id = ParamDefinitionId.Create(paramName);
        return await DbSet.FirstOrDefaultAsync(item => item.Id == id, cancellationToken);
    }

    /// <summary>
    /// 判断指定参数名是否已存在。
    /// </summary>
    public Task<bool> ExistsByNameAsync(
        string paramName,
        CancellationToken cancellationToken = default)
    {
        var id = ParamDefinitionId.Create(paramName);
        return DbSet.AnyAsync(item => item.Id == id, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ParamDefinition>> ListAsync(CancellationToken cancellationToken = default)
    {
        var items = await DbSet.AsNoTracking().ToListAsync(cancellationToken);
        return items
            .OrderBy(item => item.ParamName, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }
}
