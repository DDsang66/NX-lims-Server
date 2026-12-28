namespace OdmNx.Host.Domain.Primitives;

/// <summary>
/// 实体基类：以标识（Id）判断相等；要求 Id 在创建后不可变更。
/// </summary>
/// <typeparam name="TId">实体标识类型（建议使用强类型 Id 值对象）。</typeparam>
public abstract class Entity<TId>
{
    /// <summary>
    /// 实体标识；EF Core / 重建流程通过受保护构造设置。
    /// </summary>
    public TId Id { get; protected set; } = default!;

    /// <summary>
    /// 供 EF Core 物化使用的无参构造。
    /// </summary>
    protected Entity()
    {
    }

    /// <summary>
    /// 使用给定标识创建实体；标识为空时抛出 <see cref="ArgumentNullException"/>。
    /// </summary>
    protected Entity(TId id)
    {
        if (id is null)
            throw new ArgumentNullException(nameof(id));

        Id = id;
    }

    /// <summary>
    /// 按实体类型与标识判断相等。
    /// </summary>
    public override bool Equals(object? obj)
        => obj is Entity<TId> other && GetType() == other.GetType() && EqualityComparer<TId>.Default.Equals(Id, other.Id);

    /// <summary>
    /// 与实体标识一致的哈希码。
    /// </summary>
    public override int GetHashCode()
        => HashCode.Combine(GetType(), Id);

    /// <summary>按标识判断两个实体是否相同。</summary>
    public static bool operator ==(Entity<TId>? left, Entity<TId>? right)
        => left is null ? right is null : left.Equals(right);

    /// <summary>按标识判断两个实体是否不同。</summary>
    public static bool operator !=(Entity<TId>? left, Entity<TId>? right)
        => !(left == right);
}
