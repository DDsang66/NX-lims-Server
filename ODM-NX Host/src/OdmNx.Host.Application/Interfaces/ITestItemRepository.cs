using OdmNx.Host.Domain.Aggregates.TestItems;
using OdmNx.Host.Domain.ValueObjects;

namespace OdmNx.Host.Application.Interfaces;

/// <summary>
/// 测试项聚合仓储端口。
/// </summary>
public interface ITestItemRepository : IRepository<TestItem, TestItemId>
{
    /// <summary>
    /// 判断测试项标识是否已存在。
    /// </summary>
    Task<bool> ExistsAsync(TestItemId id, CancellationToken cancellationToken = default);

    /// <summary>读取全部测试项（含需求组，按标识排序）。</summary>
    Task<IReadOnlyList<TestItem>> ListAsync(CancellationToken cancellationToken = default);
}
