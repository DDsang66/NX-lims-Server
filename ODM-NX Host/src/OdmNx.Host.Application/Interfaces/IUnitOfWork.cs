using OdmNx.Host.Application.Contracts;

namespace OdmNx.Host.Application.Interfaces;

/// <summary>
/// 工作单元端口：封装宿主新库的事务边界与保存操作。
/// </summary>
public interface IUnitOfWork
{
    /// <summary>
    /// 保存当前工作单元内所有变更并返回受影响行数。
    /// </summary>
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// 在数据库事务中执行操作并在成功时保存变更后提交；异常时回滚并重新抛出。
    /// </summary>
    Task<T> ExecuteInTransactionAsync<T>(
        Func<CancellationToken, Task<T>> action,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 在数据库事务中执行无返回值操作并在成功时保存变更后提交；异常时回滚并重新抛出。
    /// </summary>
    Task ExecuteInTransactionAsync(
        Func<CancellationToken, Task> action,
        CancellationToken cancellationToken = default);
}
