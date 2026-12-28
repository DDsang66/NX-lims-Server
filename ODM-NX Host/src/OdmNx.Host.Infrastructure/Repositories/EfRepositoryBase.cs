using Microsoft.EntityFrameworkCore;
using OdmNx.Host.Application.Interfaces;
using OdmNx.Host.Domain.Primitives;
using OdmNx.Host.Infrastructure.Persistence;

namespace OdmNx.Host.Infrastructure.Repositories;

/// <summary>
/// EF Core 仓储通用基类：提供按标识读取、新增、更新、删除的最小实现；
/// 具体聚合仓储按需继承并补充聚合专属查询，不向应用层泄露 DbContext/IQueryable。
/// </summary>
/// <typeparam name="TEntity">实体/聚合类型。</typeparam>
/// <typeparam name="TId">实体标识类型。</typeparam>
public abstract class EfRepositoryBase<TEntity, TId> : IRepository<TEntity, TId>
    where TEntity : Entity<TId>
{
    /// <summary>当前请求作用域内的宿主 DbContext。</summary>
    protected HostDbContext DbContext { get; }

    /// <summary>当前实体的 DbSet。</summary>
    protected DbSet<TEntity> DbSet => DbContext.Set<TEntity>();

    /// <summary>注入宿主 DbContext。</summary>
    protected EfRepositoryBase(HostDbContext dbContext)
    {
        DbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
    }

    /// <summary>
    /// 按标识读取实体；不存在时返回 null。
    /// </summary>
    public virtual async ValueTask<TEntity?> GetByIdAsync(
        TId id,
        CancellationToken cancellationToken = default)
    {
        if (id is null)
            throw new ArgumentNullException(nameof(id));

        return await DbSet.FindAsync(new object?[] { id }, cancellationToken);
    }

    /// <summary>
    /// 将实体加入当前工作单元，实际落库由 <see cref="IUnitOfWork.SaveChangesAsync"/> 完成。
    /// </summary>
    public virtual async ValueTask AddAsync(TEntity entity, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entity);
        await DbSet.AddAsync(entity, cancellationToken);
    }

    /// <summary>
    /// 将实体标记为已修改。
    /// </summary>
    public virtual void Update(TEntity entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        DbSet.Update(entity);
    }

    /// <summary>
    /// 将实体标记为待删除。
    /// </summary>
    public virtual void Remove(TEntity entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        DbSet.Remove(entity);
    }
}
