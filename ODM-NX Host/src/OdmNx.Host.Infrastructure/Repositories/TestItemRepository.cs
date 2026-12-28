using Microsoft.EntityFrameworkCore;
using OdmNx.Host.Application.Interfaces;
using OdmNx.Host.Domain.Aggregates.TestItems;
using OdmNx.Host.Domain.ValueObjects;
using OdmNx.Host.Infrastructure.Persistence;

namespace OdmNx.Host.Infrastructure.Repositories;

/// <summary>
/// 测试项聚合 EF 仓储实现。
/// </summary>
public sealed class TestItemRepository
    : EfRepositoryBase<TestItem, TestItemId>, ITestItemRepository
{
    /// <summary>注入宿主 DbContext。</summary>
    public TestItemRepository(HostDbContext dbContext)
        : base(dbContext)
    {
    }

    /// <summary>
    /// 按标识读取测试项及其需求组与需求项；不存在返回 null。
    /// </summary>
    public override async ValueTask<TestItem?> GetByIdAsync(
        TestItemId id,
        CancellationToken cancellationToken = default)
    {
        if (id is null)
            throw new ArgumentNullException(nameof(id));

        return await DbSet.FirstOrDefaultAsync(item => item.Id == id, cancellationToken);
    }

    /// <summary>
    /// 判断测试项标识是否已存在。
    /// </summary>
    public Task<bool> ExistsAsync(TestItemId id, CancellationToken cancellationToken = default)
    {
        if (id is null)
            throw new ArgumentNullException(nameof(id));

        return DbSet.AnyAsync(item => item.Id == id, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<TestItem>> ListAsync(CancellationToken cancellationToken = default)
    {
        var items = await DbSet.AsNoTracking().ToListAsync(cancellationToken);
        return items
            .OrderBy(item => item.Id.Value, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }
}
