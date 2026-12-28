using OdmNx.Host.Domain.Aggregates.Buyers;
using OdmNx.Host.Domain.ValueObjects;

namespace OdmNx.Host.Application.Interfaces;

/// <summary>买家聚合仓储端口。</summary>
public interface IBuyerRepository : IRepository<Buyer, BuyerId>
{
    /// <summary>判断买家标识是否已存在。</summary>
    Task<bool> ExistsAsync(BuyerId id, CancellationToken cancellationToken = default);

    /// <summary>读取全部买家（含套餐/策略，按标识排序）。</summary>
    Task<IReadOnlyList<Buyer>> ListAsync(CancellationToken cancellationToken = default);
}
