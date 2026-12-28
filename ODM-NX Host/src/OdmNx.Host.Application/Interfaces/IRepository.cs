namespace OdmNx.Host.Application.Interfaces;

/// <summary>
/// 聚合仓储通用端口。具体聚合应定义各自的仓储接口并继承/实现本契约，
/// 避免持久化实现（EF/DbContext）泄露到应用层。
/// </summary>
/// <typeparam name="TEntity">聚合/实体类型。</typeparam>
/// <typeparam name="TId">标识类型。</typeparam>
public interface IRepository<TEntity, in TId>
    where TEntity : class
{
    /// <summary>
    /// 按标识读取实体；不存在时返回 null。
    /// </summary>
    ValueTask<TEntity?> GetByIdAsync(TId id, CancellationToken cancellationToken = default);

    /// <summary>
    /// 新增实体到当前工作单元（通常不立即保存，由 <c>IUnitOfWork.SaveChangesAsync</c> 提交）。
    /// </summary>
    ValueTask AddAsync(TEntity entity, CancellationToken cancellationToken = default);

    /// <summary>
    /// 标记实体为已修改。
    /// </summary>
    void Update(TEntity entity);

    /// <summary>
    /// 标记实体为待删除。
    /// </summary>
    void Remove(TEntity entity);
}
