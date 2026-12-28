using Microsoft.EntityFrameworkCore;
using OdmNx.Host.Application.Interfaces;
using OdmNx.Host.Domain.Aggregates.ParameterScopes;
using OdmNx.Host.Domain.Enums;
using OdmNx.Host.Domain.ValueObjects;
using OdmNx.Host.Infrastructure.Persistence;
using OdmNx.Host.Infrastructure.Repositories;
using Xunit;

namespace OdmNx.Host.Infrastructure.Tests;

public sealed class ParameterScopePersistenceTests
{
    /// <summary>验证标准/标准族/设备配置及贡献声明的 EF 映射往返。</summary>
    [Fact]
    public async Task ParameterScopes_RoundTrip()
    {
        var databaseName = Guid.NewGuid().ToString("N");
        var options = new DbContextOptionsBuilder<HostDbContext>()
            .UseInMemoryDatabase(databaseName)
            .Options;
        var clock = new MutableClock(new DateTime(2026, 12, 24, 7, 0, 0, DateTimeKind.Utc));

        using (var context = new HostDbContext(options, clock))
        {
            var family = StandardFamily.Create(
                StandardFamilyId.Create("ISO-12945"),
                "Pilling Family",
                ruleSetRef: "family-rules-v1",
                providedCapabilities: new[] { "PillingTest" });
            family.SetContribution("PillingGrade", isDefaultProducer: true, priority: 5, requiredInputs: new[] { "Fabric" });

            var standard = Standard.Create(
                StandardId.Create("ISO-12945-2"),
                "Pilling 2",
                StandardFamilyId.Create("ISO-12945"),
                description: "desc",
                ruleSetRef: "standard-rules-v1",
                providedCapabilities: new[] { "PillingTest" });
            standard.SetContribution("PillingGrade", priority: 10, requiredInputs: new[] { "Fabric", "WashCycles" });

            var profile = ProcedureProfile.Create(
                ProcedureProfileId.Create("Miele-W1"),
                "Miele W1",
                providedCapabilities: new[] { "PreWashProcedure" });
            profile.SetContribution("WashProgram", requiredInputs: new[] { "MachineModel" });

            await new StandardFamilyRepository(context).AddAsync(family);
            await new StandardRepository(context).AddAsync(standard);
            await new ProcedureProfileRepository(context).AddAsync(profile);
            await context.SaveChangesAsync();
        }

        using (var context = new HostDbContext(options, clock))
        {
            var family = await new StandardFamilyRepository(context).GetByIdAsync(StandardFamilyId.Create("iso-12945"));
            Assert.NotNull(family);
            Assert.Equal("ISO-12945", family!.Code);
            Assert.Equal(new[] { "PillingTest" }, family.ProvidedCapabilities);
            var familyContribution = Assert.Single(family.ProvidedParameters);
            Assert.Equal("PillingGrade", familyContribution.ParamName);
            Assert.True(familyContribution.IsDefaultProducer);
            Assert.Equal(5, familyContribution.Priority);
            Assert.Equal(new[] { "Fabric" }, familyContribution.RequiredInputs);

            var standard = await new StandardRepository(context).GetByIdAsync(StandardId.Create("ISO-12945-2"));
            Assert.NotNull(standard);
            Assert.Equal(StandardFamilyId.Create("ISO-12945"), standard!.FamilyId);
            Assert.Equal("standard-rules-v1", standard.RuleSetRef);
            var standardContribution = Assert.Single(standard.ProvidedParameters);
            Assert.Equal(new[] { "Fabric", "WashCycles" }, standardContribution.RequiredInputs);

            var profile = await new ProcedureProfileRepository(context).GetByIdAsync(ProcedureProfileId.Create("Miele-W1"));
            Assert.NotNull(profile);
            Assert.Equal("Miele W1", profile!.Name);
            Assert.Equal(new[] { "PreWashProcedure" }, profile.ProvidedCapabilities);
            Assert.Equal("WashProgram", Assert.Single(profile.ProvidedParameters).ParamName);
        }
    }

    private sealed class MutableClock : IClock
    {
        public MutableClock(DateTime utcNow) => UtcNow = utcNow;
        public DateTime UtcNow { get; set; }
    }
}
