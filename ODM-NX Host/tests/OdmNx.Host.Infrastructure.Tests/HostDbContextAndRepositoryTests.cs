using Microsoft.EntityFrameworkCore;
using OdmNx.Host.Application.Interfaces;
using OdmNx.Host.Domain.Primitives;
using OdmNx.Host.Infrastructure.Persistence;
using OdmNx.Host.Infrastructure.Repositories;
using Xunit;

namespace OdmNx.Host.Infrastructure.Tests;

public sealed class HostDbContextAndRepositoryTests
{
    /// <summary>验证保存时自动填充创建/更新 UTC 审计时间，仓库基类可完成增查改删。</summary>
    [Fact]
    public async Task HostDbContext_AppliesAuditAndRepositoryBaseWorks()
    {
        var databaseName = Guid.NewGuid().ToString("N");
        var options = new DbContextOptionsBuilder<HostDbContext>()
            .UseInMemoryDatabase(databaseName)
            .Options;

        var firstClock = new FakeClock(new DateTime(2026, 12, 24, 1, 0, 0, DateTimeKind.Utc));
        using (var context = new TestHostDbContext(options, firstClock))
        {
            var repository = new TestAggregateRepository(context);
            var entity = new TestAggregate("agg-1", "initial");

            await repository.AddAsync(entity);
            await context.SaveChangesAsync();

            Assert.Equal(firstClock.UtcNow, entity.CreatedAtUtc);
            Assert.Null(entity.UpdatedAtUtc);
        }

        var secondClock = new FakeClock(new DateTime(2026, 12, 24, 2, 0, 0, DateTimeKind.Utc));
        using (var context = new TestHostDbContext(options, secondClock))
        {
            var repository = new TestAggregateRepository(context);
            var loaded = await repository.GetByIdAsync("agg-1");
            Assert.NotNull(loaded);
            Assert.Equal("initial", loaded!.Name);
            Assert.Equal(new DateTime(2026, 12, 24, 1, 0, 0, DateTimeKind.Utc), loaded.CreatedAtUtc);

            loaded.Rename("renamed");
            await context.SaveChangesAsync();

            Assert.Equal(secondClock.UtcNow, loaded.UpdatedAtUtc);
            Assert.Equal(loaded.CreatedAtUtc, new DateTime(2026, 12, 24, 1, 0, 0, DateTimeKind.Utc));

            repository.Remove(loaded);
            await context.SaveChangesAsync();
            Assert.Null(await repository.GetByIdAsync("agg-1"));
        }
    }

    /// <summary>验证工作单元保存当前工作单元变更（InMemory provider 不覆盖真实事务路径）。</summary>
    [Fact]
    public async Task HostUnitOfWork_SavesChanges()
    {
        var databaseName = Guid.NewGuid().ToString("N");
        var options = new DbContextOptionsBuilder<HostDbContext>()
            .UseInMemoryDatabase(databaseName)
            .Options;

        using var context = new TestHostDbContext(options, new FakeClock(DateTime.UtcNow));
        var unitOfWork = new HostUnitOfWork(context);
        var repository = new TestAggregateRepository(context);

        await repository.AddAsync(new TestAggregate("agg-ok", "ok"));

        // InMemory provider 不支持真实事务，这里验证非事务路径的保存行为。
        var rows = await unitOfWork.SaveChangesAsync();
        Assert.Equal(1, rows);
        Assert.NotNull(await repository.GetByIdAsync("agg-ok"));
    }

    private sealed class TestAggregate : AuditableAggregateRoot<string>
    {
        private TestAggregate()
        {
        }

        public TestAggregate(string id, string name)
            : base(id)
        {
            Name = name;
        }

        public string Name { get; private set; } = string.Empty;

        public void Rename(string name) => Name = name;
    }

    private sealed class TestAggregateRepository : EfRepositoryBase<TestAggregate, string>
    {
        public TestAggregateRepository(HostDbContext dbContext)
            : base(dbContext)
        {
        }
    }

    private sealed class TestHostDbContext : HostDbContext
    {
        public TestHostDbContext(DbContextOptions<HostDbContext> options, IClock clock)
            : base(options, clock)
        {
        }

        public DbSet<TestAggregate> TestAggregates => Set<TestAggregate>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);
            modelBuilder.Entity<TestAggregate>(entity =>
            {
                entity.ToTable("test_aggregates");
                entity.HasKey(item => item.Id);
                entity.Property(item => item.Name).HasMaxLength(100);
            });
        }
    }

    private sealed class FakeClock : IClock
    {
        public FakeClock(DateTime utcNow)
        {
            UtcNow = utcNow;
        }

        public DateTime UtcNow { get; }
    }
}
