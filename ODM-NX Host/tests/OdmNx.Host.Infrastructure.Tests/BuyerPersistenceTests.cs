using Microsoft.EntityFrameworkCore;
using OdmNx.Host.Application.Interfaces;
using OdmNx.Host.Domain.Aggregates.Buyers;
using OdmNx.Host.Domain.Enums;
using OdmNx.Host.Domain.ValueObjects;
using OdmNx.Host.Infrastructure.Persistence;
using OdmNx.Host.Infrastructure.Repositories;
using Xunit;

namespace OdmNx.Host.Infrastructure.Tests;

public sealed class BuyerPersistenceTests
{
    /// <summary>验证买家聚合含套餐、套餐行、策略的 EF 映射往返与更新审计。</summary>
    [Fact]
    public async Task Buyer_RoundTripsPackagesLinesAndPolicies()
    {
        var databaseName = Guid.NewGuid().ToString("N");
        var options = new DbContextOptionsBuilder<HostDbContext>()
            .UseInMemoryDatabase(databaseName)
            .Options;
        var clock = new MutableClock(new DateTime(2026, 12, 24, 8, 0, 0, DateTimeKind.Utc));

        using (var context = new HostDbContext(options, clock))
        {
            var buyer = Buyer.Create(BuyerId.Create("Mango"), "Mango Buyer", "desc");
            buyer.AddPackage(BuyerPackageId.Create("PKG-A"), "A套餐", "A", "2.0", ScopeStatus.Active);
            buyer.AddPackageLine(
                BuyerPackageId.Create("PKG-A"),
                BuyerPackageLineId.Create("L-1"),
                testItemId: TestItemId.Create("DIM_001"),
                standardId: StandardId.Create("ISO-12945-2"),
                ruleSetRef: "manual-ref",
                priority: 10,
                isDefault: true,
                description: "line desc");
            buyer.AddManualPolicy(
                "PreWashPolicy",
                BuyerManualPolicyType.RequirementPolicy,
                "mango-policy-v1",
                targetScope: "DIM_001",
                targetParameters: new[] { "WashCycles", "WashTemperature" },
                isEnabled: true);

            var repository = new BuyerRepository(context);
            await repository.AddAsync(buyer);
            await context.SaveChangesAsync();
            Assert.Equal(clock.UtcNow, buyer.CreatedAtUtc);
            Assert.True(await repository.ExistsAsync(BuyerId.Create("mango")));
        }

        clock.UtcNow = new DateTime(2026, 12, 24, 9, 0, 0, DateTimeKind.Utc);
        using (var context = new HostDbContext(options, clock))
        {
            var repository = new BuyerRepository(context);
            var loaded = await repository.GetByIdAsync(BuyerId.Create("MANGO"));
            Assert.NotNull(loaded);
            Assert.Equal("Mango Buyer", loaded!.Name);
            var package = Assert.Single(loaded.Packages);
            Assert.Equal("PKG-A", package.PackageId.Value);
            Assert.Equal("A套餐", package.MenuName);
            Assert.Equal("2.0", package.Version);
            var line = Assert.Single(package.Lines);
            Assert.Equal("DIM_001", line.TestItemId!.Value);
            Assert.Equal("ISO-12945-2", line.StandardId!.Value);
            Assert.Null(line.StandardFamilyId);
            Assert.Equal(10, line.Priority);
            Assert.True(line.IsDefault);

            var policy = Assert.Single(loaded.ManualPolicies);
            Assert.Equal(new[] { "WashCycles", "WashTemperature" }, policy.TargetParameters);

            loaded.UpdateManualPolicy(
                "PreWashPolicy",
                BuyerManualPolicyType.OverrideRuleSet,
                "mango-override-v2",
                null,
                new[] { "WashCycles" },
                false);
            repository.Update(loaded);
            await context.SaveChangesAsync();
            Assert.Equal(clock.UtcNow, loaded.UpdatedAtUtc);
        }

        using (var context = new HostDbContext(options, clock))
        {
            var loaded = await new BuyerRepository(context).GetByIdAsync(BuyerId.Create("Mango"));
            var policy = Assert.Single(loaded!.ManualPolicies);
            Assert.Equal(BuyerManualPolicyType.OverrideRuleSet, policy.PolicyType);
            Assert.Equal(new[] { "WashCycles" }, policy.TargetParameters);
            Assert.False(policy.IsEnabled);
        }
    }

    private sealed class MutableClock : IClock
    {
        public MutableClock(DateTime utcNow) => UtcNow = utcNow;
        public DateTime UtcNow { get; set; }
    }
}
