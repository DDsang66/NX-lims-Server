namespace OdmNx.Host.Domain.Primitives;

/// <summary>
/// 聚合根基类：在实体基础上收集待发布的领域事件。
/// </summary>
/// <typeparam name="TId">聚合标识类型。</typeparam>
public abstract class AggregateRoot<TId> : Entity<TId>
{
    private readonly List<IDomainEvent> _domainEvents = new();

    /// <summary>供 EF Core 物化使用的无参构造。</summary>
    protected AggregateRoot()
    {
    }

    /// <summary>使用给定标识创建聚合根。</summary>
    protected AggregateRoot(TId id)
        : base(id)
    {
    }

    /// <summary>当前聚合待发布的领域事件只读集合。</summary>
    public IReadOnlyCollection<IDomainEvent> DomainEvents => _domainEvents.AsReadOnly();

    /// <summary>
    /// 向当前聚合追加一个领域事件。
    /// </summary>
    protected void AddDomainEvent(IDomainEvent domainEvent)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        _domainEvents.Add(domainEvent);
    }

    /// <summary>
    /// 清空当前聚合的待发布领域事件（通常在事件成功分发后调用）。
    /// </summary>
    public void ClearDomainEvents() => _domainEvents.Clear();
}
