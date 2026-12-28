using Microsoft.EntityFrameworkCore;
using OdmNx.Host.Application.Interfaces;
using OdmNx.Host.Domain.Aggregates.ParamDefinitions;
using OdmNx.Host.Domain.Enums;
using OdmNx.Host.Domain.ValueObjects;
using OdmNx.Host.Infrastructure.Persistence;
using OdmNx.Host.Infrastructure.Repositories;
using Xunit;

namespace OdmNx.Host.Infrastructure.Tests;

public sealed class ParamDefinitionPersistenceTests
{
    /// <summary>验证 ParamDefinition EF 映射可完成保存、查询、更新与 JSON 允许值往返。</summary>
    [Fact]
    public async Task ParamDefinition_RoundTripsThroughEfMapping()
    {
        var databaseName = Guid.NewGuid().ToString("N");
        var options = new DbContextOptionsBuilder<HostDbContext>()
            .UseInMemoryDatabase(databaseName)
            .Options;

        var clock = new MutableClock(new DateTime(2026, 12, 24, 3, 0, 0, DateTimeKind.Utc));
        using (var context = new HostDbContext(options, clock))
        {
            var repository = new ParamDefinitionRepository(context);
            var entity = ParamDefinition.Create(
                ParamDefinitionId.Create("FiberType"),
                ParamValueType.String,
                displayName: "Fiber Type",
                description: "面料类型",
                unit: "code",
                precision: null,
                allowedValues: new object?[] { "Cotton", "Wool" });
            entity.Activate();

            await repository.AddAsync(entity);
            await context.SaveChangesAsync();

            Assert.Equal(clock.UtcNow, entity.CreatedAtUtc);
            Assert.True(await repository.ExistsByNameAsync("fibertype"));
        }

        clock.UtcNow = new DateTime(2026, 12, 24, 4, 0, 0, DateTimeKind.Utc);
        using (var context = new HostDbContext(options, clock))
        {
            var repository = new ParamDefinitionRepository(context);
            var loaded = await repository.GetByNameAsync("FIBERTYPE");

            Assert.NotNull(loaded);
            Assert.Equal("FiberType", loaded!.ParamName);
            Assert.Equal(ParamValueType.String, loaded.ValueType);
            Assert.Equal("Fiber Type", loaded.DisplayName);
            Assert.Equal("面料类型", loaded.Description);
            Assert.Equal("code", loaded.Unit);
            Assert.Equal(ParamDefinitionStatus.Active, loaded.Status);
            Assert.Equal(new object?[] { "Cotton", "Wool" }, loaded.AllowedValues);

            loaded.UpdateDetails(
                ParamValueType.String,
                displayName: "Fiber Type v2",
                description: null,
                unit: null,
                precision: null,
                allowedValues: new object?[] { "Cotton" });
            await context.SaveChangesAsync();

            Assert.Equal(clock.UtcNow, loaded.UpdatedAtUtc);
        }

        using (var context = new HostDbContext(options, clock))
        {
            var loaded = await new ParamDefinitionRepository(context).GetByNameAsync("FiberType");
            Assert.NotNull(loaded);
            Assert.Equal("Fiber Type v2", loaded!.DisplayName);
            Assert.Equal(new object?[] { "Cotton" }, loaded.AllowedValues);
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
