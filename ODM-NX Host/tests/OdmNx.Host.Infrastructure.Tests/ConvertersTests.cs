using Microsoft.EntityFrameworkCore;
using OdmNx.Host.Infrastructure.Persistence.Converters;
using Xunit;

namespace OdmNx.Host.Infrastructure.Tests;

public sealed class ConvertersTests
{
    /// <summary>验证 UTC DateTime 转换器把 Unspecified/Local 归一化为 UTC，读取时标记 UTC Kind。</summary>
    [Fact]
    public void UtcDateTimeConverter_NormalizesAndMarksUtc()
    {
        var converter = new UtcDateTimeConverter();
        var toProvider = converter.ConvertToProviderExpression.Compile();
        var fromProvider = converter.ConvertFromProviderExpression.Compile();

        var unspecified = new DateTime(2026, 12, 24, 8, 0, 0, DateTimeKind.Unspecified);
        var stored = toProvider(unspecified);
        Assert.Equal(DateTimeKind.Utc, stored.Kind);
        Assert.Equal(unspecified.Ticks, stored.Ticks);

        var read = fromProvider(new DateTime(2026, 12, 24, 8, 0, 0, DateTimeKind.Unspecified));
        Assert.Equal(DateTimeKind.Utc, read.Kind);

        var nullableConverter = new NullableUtcDateTimeConverter();
        var nullableToProvider = nullableConverter.ConvertToProviderExpression.Compile();
        Assert.Null(nullableToProvider(null));
        Assert.Equal(DateTimeKind.Utc, nullableToProvider(unspecified)!.Value.Kind);
    }

    /// <summary>验证 JSON 值转换器往返与比较器的深度相等/快照行为。</summary>
    [Fact]
    public void HostJsonValueConverters_RoundTripAndCompare()
    {
        var converter = HostJsonValueConverters.CreateConverter<TestPayload>();
        var toProvider = converter.ConvertToProviderExpression.Compile();
        var fromProvider = converter.ConvertFromProviderExpression.Compile();

        var payload = new TestPayload("sample", 2, TestKind.Primary, new List<string> { "a", "b" });
        var json = toProvider(payload);
        Assert.Contains("\"kind\":\"Primary\"", json);

        var roundTrip = fromProvider(json);
        Assert.Equal(payload.Name, roundTrip.Name);
        Assert.Equal(payload.Count, roundTrip.Count);
        Assert.Equal(payload.Kind, roundTrip.Kind);
        Assert.Equal(payload.Tags, roundTrip.Tags);

        var comparer = HostJsonValueConverters.CreateComparer<TestPayload>();
        var same = new TestPayload("sample", 2, TestKind.Primary, new List<string> { "a", "b" });
        var different = new TestPayload("sample", 2, TestKind.Primary, new List<string> { "a", "c" });

        Assert.True(comparer.Equals(payload, same));
        Assert.False(comparer.Equals(payload, different));
        Assert.Equal(comparer.GetHashCode(payload), comparer.GetHashCode(same));

        var snapshot = (TestPayload)comparer.Snapshot(payload);
        Assert.NotSame(payload, snapshot);
        Assert.Equal(payload.Tags, snapshot.Tags);
        Assert.Equal(payload.Name, snapshot.Name);
    }

    /// <summary>验证 HostDbContext 使用约定默认 schema，可构建模型而不连接数据库。</summary>
    [Fact]
    public void HostDbContext_UsesDefaultSchema()
    {
        var hostOptions = new DbContextOptionsBuilder<OdmNx.Host.Infrastructure.Persistence.HostDbContext>()
            .UseSqlServer("Server=(localdb)\\MSSQLLocalDB;Database=OdmNxHost;Trusted_Connection=True;TrustServerCertificate=True")
            .Options;

        using var context = new OdmNx.Host.Infrastructure.Persistence.HostDbContext(hostOptions, new FakeClock());
        Assert.Equal(OdmNx.Host.Infrastructure.Persistence.HostDbContext.DefaultSchema, context.Model.GetDefaultSchema());
    }

    private enum TestKind
    {
        Primary,
        Secondary
    }

    private sealed record TestPayload(
        string Name,
        int Count,
        TestKind Kind,
        List<string> Tags);

    private sealed class FakeClock : OdmNx.Host.Application.Interfaces.IClock
    {
        public DateTime UtcNow => new(2026, 12, 24, 0, 0, 0, DateTimeKind.Utc);
    }
}
