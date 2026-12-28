using OdmNx.Host.Domain.Primitives;
using Xunit;

namespace OdmNx.Host.Domain.Tests;

public sealed class PrimitivesTests
{
    /// <summary>验证值对象按类型与组件值判断相等。</summary>
    [Fact]
    public void ValueObject_ComparesByComponents()
    {
        var left = new TestMoney(10m, "CNY");
        var right = new TestMoney(10m, "CNY");
        var different = new TestMoney(11m, "CNY");

        Assert.Equal(left, right);
        Assert.True(left == right);
        Assert.NotEqual(left, different);
        Assert.Equal(left.GetHashCode(), right.GetHashCode());
    }

    /// <summary>验证实体按标识判断相等，不同标识不相等。</summary>
    [Fact]
    public void Entity_ComparesById()
    {
        var left = new TestEntity("id-1");
        var right = new TestEntity("id-1");
        var different = new TestEntity("id-2");

        Assert.Equal(left, right);
        Assert.NotEqual(left, different);
    }

    /// <summary>验证聚合根可以收集并清空领域事件。</summary>
    [Fact]
    public void AggregateRoot_CollectsAndClearsDomainEvents()
    {
        var aggregate = new TestAggregate("agg-1");
        aggregate.Raise();

        var domainEvent = Assert.Single(aggregate.DomainEvents);
        Assert.IsType<TestDomainEvent>(domainEvent);

        aggregate.ClearDomainEvents();
        Assert.Empty(aggregate.DomainEvents);
    }

    /// <summary>验证可审计聚合根通过接口方法写入 UTC 审计字段。</summary>
    [Fact]
    public void AuditableAggregateRoot_MarksCreatedAndUpdated()
    {
        var aggregate = new TestAggregate("agg-2");
        var auditable = (IAuditableEntity)aggregate;

        auditable.MarkCreated(new DateTime(2026, 12, 24, 1, 2, 3, DateTimeKind.Unspecified), "creator");
        Assert.Equal(DateTimeKind.Utc, aggregate.CreatedAtUtc.Kind);
        Assert.Equal("creator", aggregate.CreatedBy);
        Assert.Null(aggregate.UpdatedAtUtc);

        auditable.MarkUpdated(new DateTime(2026, 12, 24, 2, 3, 4, DateTimeKind.Utc), "updater");
        Assert.Equal("updater", aggregate.UpdatedBy);
        Assert.NotNull(aggregate.UpdatedAtUtc);
        Assert.Null(aggregate.RowVersion);
    }

    /// <summary>验证领域异常携带稳定错误码。</summary>
    [Fact]
    public void DomainException_CarriesCode()
    {
        var exception = new DomainException("invalid state", "TEST_CODE");

        Assert.Equal("invalid state", exception.Message);
        Assert.Equal("TEST_CODE", exception.Code);
    }

    /// <summary>验证领域层不引用 EF/ASP.NET/宿主应用或 ODM-NX Core 实现程序集。</summary>
    [Fact]
    public void DomainAssembly_HasNoInfrastructureOrHostDependencies()
    {
        var references = typeof(DomainAssemblyMarker).Assembly
            .GetReferencedAssemblies()
            .Select(reference => reference.Name ?? string.Empty)
            .ToList();

        Assert.DoesNotContain(references, name => name.StartsWith("Microsoft.EntityFrameworkCore", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(references, name => name.StartsWith("Microsoft.AspNetCore", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(references, name => name.StartsWith("OdmNx.Host.Application", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(references, name => name.StartsWith("OdmNx.Host.Infrastructure", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(references, name => name.StartsWith("OdmNx.ParamEngine", StringComparison.OrdinalIgnoreCase));
    }

    private sealed class TestMoney : ValueObject
    {
        public TestMoney(decimal amount, string currency)
        {
            Amount = amount;
            Currency = currency;
        }

        public decimal Amount { get; }
        public string Currency { get; }

        protected override IEnumerable<object?> GetEqualityComponents()
        {
            yield return Amount;
            yield return Currency;
        }
    }

    private sealed class TestEntity : Entity<string>
    {
        public TestEntity(string id)
            : base(id)
        {
        }
    }

    private sealed class TestAggregate : AuditableAggregateRoot<string>
    {
        public TestAggregate(string id)
            : base(id)
        {
        }

        public void Raise() => AddDomainEvent(new TestDomainEvent());
    }

    private sealed record TestDomainEvent : IDomainEvent;
}
