namespace OdmNx.Host.Domain.Primitives;

/// <summary>
/// 可审计实体契约：由 Infrastructure 在保存时统一填充创建/更新时间与操作人。
/// 时间统一使用 UTC。
/// </summary>
public interface IAuditableEntity
{
    /// <summary>创建时间（UTC）。</summary>
    DateTime CreatedAtUtc { get; }

    /// <summary>最近更新时间（UTC）。</summary>
    DateTime? UpdatedAtUtc { get; }

    /// <summary>创建人标识（可选）。</summary>
    string? CreatedBy { get; }

    /// <summary>最近更新人标识（可选）。</summary>
    string? UpdatedBy { get; }

    /// <summary>标记实体为新建并记录创建审计信息。</summary>
    void MarkCreated(DateTime utcNow, string? actor);

    /// <summary>标记实体为已更新并记录更新审计信息。</summary>
    void MarkUpdated(DateTime utcNow, string? actor);
}

/// <summary>
/// 乐观并发控制契约：RowVersion 由数据库或并发机制维护。
/// </summary>
public interface IConcurrencyEntity
{
    /// <summary>并发令牌（SQL Server rowversion）。</summary>
    byte[]? RowVersion { get; }
}

/// <summary>
/// 带审计字段与并发令牌的聚合根基类。
/// </summary>
/// <typeparam name="TId">聚合标识类型。</typeparam>
public abstract class AuditableAggregateRoot<TId> : AggregateRoot<TId>, IAuditableEntity, IConcurrencyEntity
{
    /// <summary>供 EF Core 物化使用的无参构造。</summary>
    protected AuditableAggregateRoot()
    {
    }

    /// <summary>使用给定标识创建聚合根。</summary>
    protected AuditableAggregateRoot(TId id)
        : base(id)
    {
    }

    /// <inheritdoc />
    public DateTime CreatedAtUtc { get; private set; }

    /// <inheritdoc />
    public DateTime? UpdatedAtUtc { get; private set; }

    /// <inheritdoc />
    public string? CreatedBy { get; private set; }

    /// <inheritdoc />
    public string? UpdatedBy { get; private set; }

    /// <inheritdoc />
    public byte[]? RowVersion { get; private set; }

    /// <inheritdoc />
    void IAuditableEntity.MarkCreated(DateTime utcNow, string? actor)
    {
        CreatedAtUtc = DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);
        CreatedBy = actor;
    }

    /// <inheritdoc />
    void IAuditableEntity.MarkUpdated(DateTime utcNow, string? actor)
    {
        UpdatedAtUtc = DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);
        UpdatedBy = actor;
    }
}
