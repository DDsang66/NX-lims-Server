using OdmNx.Host.Application.Interfaces;

namespace OdmNx.Host.Infrastructure.Persistence;

/// <summary>
/// 基于 <see cref="HostDbContext"/> 的工作单元实现：统一保存与事务边界管理。
/// </summary>
public sealed class HostUnitOfWork : IUnitOfWork
{
    private readonly HostDbContext _dbContext;

    /// <summary>注入宿主 DbContext。</summary>
    public HostUnitOfWork(HostDbContext dbContext)
    {
        _dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
    }

    /// <summary>
    /// 保存当前工作单元的所有变更。
    /// </summary>
    public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
        => _dbContext.SaveChangesAsync(cancellationToken);

    /// <summary>
    /// 在数据库事务内执行操作，成功时保存变更并提交；异常时回滚并重新抛出。
    /// </summary>
    public async Task<T> ExecuteInTransactionAsync<T>(
        Func<CancellationToken, Task<T>> action,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(action);

        await using var transaction = await _dbContext.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            var result = await action(cancellationToken);
            await _dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return result;
        }
        catch
        {
            await transaction.RollbackAsync(CancellationToken.None);
            throw;
        }
    }

    /// <summary>
    /// 在数据库事务内执行无返回值操作，成功时保存变更并提交；异常时回滚并重新抛出。
    /// </summary>
    public async Task ExecuteInTransactionAsync(
        Func<CancellationToken, Task> action,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(action);

        await ExecuteInTransactionAsync<object?>(
            async ct =>
            {
                await action(ct);
                return null;
            },
            cancellationToken);
    }
}
