using Microsoft.EntityFrameworkCore;
using OdmNx.Host.Application.Interfaces;
using OdmNx.Host.Domain.Aggregates.TestItems;
using OdmNx.Host.Domain.Enums;
using OdmNx.Host.Domain.ValueObjects;
using OdmNx.Host.Infrastructure.Persistence;
using OdmNx.Host.Infrastructure.Repositories;
using Xunit;

namespace OdmNx.Host.Infrastructure.Tests;

public sealed class TestItemPersistenceTests
{
    /// <summary>验证测试项聚合（含 owned 需求组/需求项、默认值 JSON）EF 保存与读取往返。</summary>
    [Fact]
    public async Task TestItem_RoundTripsWithGroupsAndRequirements()
    {
        var databaseName = Guid.NewGuid().ToString("N");
        var options = new DbContextOptionsBuilder<HostDbContext>()
            .UseInMemoryDatabase(databaseName)
            .Options;

        var clock = new MutableClock(new DateTime(2026, 12, 24, 5, 0, 0, DateTimeKind.Utc));
        using (var context = new HostDbContext(options, clock))
        {
            var repository = new TestItemRepository(context);
            var item = TestItem.Create(
                TestItemId.Create("DIM_001"),
                "Dimensional Stability",
                "尺寸稳定性",
                "desc",
                TestGroup.Physics);
            item.AddRequirementGroup("PreWash", "预洗", RequirementGroupRole.Preparation, "{\"$type\":\"and\"}");
            item.SetRequirement(
                "PreWash",
                "FiberType",
                isRequired: false,
                missingPolicy: RequirementMissingPolicy.UseDefault,
                defaultValue: "Cotton",
                sourcePreference: "ISO");
            item.SetRequirement(
                "PreWash",
                "WashCycles",
                isRequired: true,
                missingPolicy: RequirementMissingPolicy.RequireInput);

            await repository.AddAsync(item);
            await context.SaveChangesAsync();

            Assert.Equal(clock.UtcNow, item.CreatedAtUtc);
            Assert.True(await repository.ExistsAsync(TestItemId.Create("dim_001")));
        }

        clock.UtcNow = new DateTime(2026, 12, 24, 6, 0, 0, DateTimeKind.Utc);
        using (var context = new HostDbContext(options, clock))
        {
            var repository = new TestItemRepository(context);
            var loaded = await repository.GetByIdAsync(TestItemId.Create("dim_001"));

            Assert.NotNull(loaded);
            Assert.Equal("DIM_001", loaded!.Id.Value);
            Assert.Equal(TestGroup.Physics, loaded.Group);
            var group = Assert.Single(loaded.RequirementGroups);
            Assert.Equal("PreWash", group.GroupKey);
            Assert.Equal(RequirementGroupRole.Preparation, group.Role);
            Assert.Equal("{\"$type\":\"and\"}", group.ActivationConditionJson);
            Assert.Equal(2, group.Requirements.Count);
            var fiber = group.Requirements.Single(r => r.ParamName == "FiberType");
            Assert.Equal(RequirementMissingPolicy.UseDefault, fiber.MissingPolicy);
            Assert.Equal("Cotton", fiber.DefaultValue);
            Assert.Equal("ISO", fiber.SourcePreference);

            loaded.SetRequirement(
                "PreWash",
                "WashCycles",
                isRequired: false,
                missingPolicy: RequirementMissingPolicy.UseDefault,
                defaultValue: 3);
            repository.Update(loaded);
            await context.SaveChangesAsync();
            Assert.Equal(clock.UtcNow, loaded.UpdatedAtUtc);
        }

        using (var context = new HostDbContext(options, clock))
        {
            var loaded = await new TestItemRepository(context).GetByIdAsync(TestItemId.Create("DIM_001"));
            var cycles = loaded!.RequirementGroups.Single().Requirements.Single(r => r.ParamName == "WashCycles");
            Assert.Equal(RequirementMissingPolicy.UseDefault, cycles.MissingPolicy);
            Assert.Equal(3L, cycles.DefaultValue);
        }
    }

    private sealed class MutableClock : IClock
    {
        public MutableClock(DateTime utcNow)
        {
            UtcNow = utcNow;
        }

        public DateTime UtcNow { get; set; }
    }
}
