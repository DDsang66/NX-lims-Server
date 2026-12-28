using Microsoft.EntityFrameworkCore;
using OdmNx.Host.Application.Interfaces;
using OdmNx.Host.Domain.Aggregates.Buyers;
using OdmNx.Host.Domain.ValueObjects;
using OdmNx.Host.Infrastructure.Persistence;

namespace OdmNx.Host.Infrastructure.Repositories;

/// <summary>
/// 买家聚合 EF 仓储实现。
/// </summary>
public sealed class BuyerRepository : EfRepositoryBase<Buyer, BuyerId>, IBuyerRepository
{
    /// <summary>注入宿主 DbContext。</summary>
    public BuyerRepository(HostDbContext dbContext) : base(dbContext)
    {
    }

    /// <inheritdoc />
    public override async ValueTask<Buyer?> GetByIdAsync(BuyerId id, CancellationToken cancellationToken = default)
    {
        if (id is null)
            throw new ArgumentNullException(nameof(id));

        return await DbSet.FirstOrDefaultAsync(item => item.Id == id, cancellationToken);
    }

    /// <inheritdoc />
    public Task<bool> ExistsAsync(BuyerId id, CancellationToken cancellationToken = default)
    {
        if (id is null)
            throw new ArgumentNullException(nameof(id));

        return DbSet.AnyAsync(item => item.Id == id, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<Buyer>> ListAsync(CancellationToken cancellationToken = default)
    {
        var items = await DbSet.AsNoTracking().ToListAsync(cancellationToken);
        return items
            .OrderBy(item => item.Id.Value, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }
}
