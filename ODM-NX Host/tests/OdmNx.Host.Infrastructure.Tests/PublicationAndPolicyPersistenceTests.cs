using Microsoft.EntityFrameworkCore;
using OdmNx.Host.Application.Interfaces;
using OdmNx.Host.Domain.Aggregates.Bindings;
using OdmNx.Host.Domain.Aggregates.Policies;
using OdmNx.Host.Domain.Aggregates.Publications;
using OdmNx.Host.Domain.Enums;
using OdmNx.Host.Domain.ValueObjects;
using OdmNx.Host.Infrastructure.Persistence;
using OdmNx.Host.Infrastructure.Providers;
using OdmNx.Host.Infrastructure.Repositories;
using Xunit;

namespace OdmNx.Host.Infrastructure.Tests;

public sealed class PublicationAndPolicyPersistenceTests
{
    private const string ValidRuleSetJson =
        "{\"version\":\"1.0.0\",\"schemaVersion\":\"1.0\",\"rules\":[{" +
        "\"ruleId\":\"R1\",\"priority\":10," +
        "\"condition\":{\"$type\":\"comparison\",\"left\":{\"$type\":\"field\",\"path\":\"A\"}," +
        "\"operator\":\"Equal\",\"right\":{\"$type\":\"literal\",\"value\":\"X\"}}," +
        "\"actions\":[{\"targetParameter\":\"B\",\"value\":{\"$type\":\"literal\",\"value\":\"Y\"}}]}]}";

    /// <summary>验证规则集发布快照、绑定及策略聚合的 EF 往返与更新审计。</summary>
    [Fact]
    public async Task Aggregates_RoundTrip()
    {
        var databaseName = Guid.NewGuid().ToString("N");
        var options = new DbContextOptionsBuilder<HostDbContext>()
            .UseInMemoryDatabase(databaseName)
            .Options;
        var clock = new MutableClock(new DateTime(2026, 12, 24, 8, 0, 0, DateTimeKind.Utc));

        Guid publicationId;
        Guid bindingId;
        Guid requirementPolicyId;
        Guid applicabilityPolicyId;

        using (var context = new HostDbContext(options, clock))
        {
            var publication = RuleSetPublication.Create(
                RuleSetScopeType.TestItem,
                "DIM_001",
                "1.0.0",
                "1.0",
                ValidRuleSetJson);
            publication.Publish(clock.UtcNow, "alice");
            publication.Activate(clock.UtcNow, "alice");
            var publicationRepository = new RuleSetPublicationRepository(context);
            await publicationRepository.AddAsync(publication);
            await context.SaveChangesAsync();
            publicationId = publication.Id;

            var binding = TestItemStandardBinding.Create(
                TestItemId.Create("DIM_001"),
                StandardId.Create("ISO-12945-2"),
                null,
                "supplement-ref",
                "producer",
                10,
                ScopeStatus.Active,
                clock.UtcNow);
            binding.SetRequirement(
                "WashCycles",
                false,
                RequirementMissingPolicy.UseDefault,
                defaultValue: 3,
                sourcePreference: "ISO-12945-2");
            var bindingRepository = new TestItemStandardBindingRepository(context);
            await bindingRepository.AddAsync(binding);
            await context.SaveChangesAsync();
            bindingId = binding.Id;

            var requirementPolicy = RequirementPolicy.Create(
                "PreWash",
                RuleSetScopeType.TestItem,
                "DIM_001",
                publication.Id,
                isEnabled: true);
            var requirementPolicyRepository = new RequirementPolicyRepository(context);
            await requirementPolicyRepository.AddAsync(requirementPolicy);
            await context.SaveChangesAsync();
            requirementPolicyId = requirementPolicy.Id;

            var applicabilityPolicy = ApplicabilityPolicy.Create(
                "ExcludeDim",
                RuleSetScopeType.Standard,
                "ISO-12945-2",
                ApplicabilityTargetType.RequirementGroup,
                "Base",
                "{\"$type\":\"literal\",\"value\":true}",
                ApplicabilityOutcome.NotApplicable,
                "STANDARD_SCOPE_EXCLUDED",
                "excluded",
                "2.0");
            var applicabilityPolicyRepository = new ApplicabilityPolicyRepository(context);
            await applicabilityPolicyRepository.AddAsync(applicabilityPolicy);
            await context.SaveChangesAsync();
            applicabilityPolicyId = applicabilityPolicy.Id;

            Assert.Equal(clock.UtcNow, publication.CreatedAtUtc);
            Assert.True(await publicationRepository.ExistsReferenceAsync("TestItem:DIM_001@1.0.0"));
        }

        clock.UtcNow = new DateTime(2026, 12, 24, 9, 0, 0, DateTimeKind.Utc);
        using (var context = new HostDbContext(options, clock))
        {
            var publication = await new RuleSetPublicationRepository(context).GetByIdAsync(publicationId);
            Assert.NotNull(publication);
            Assert.Equal("TestItem:DIM_001@1.0.0", publication!.Reference);
            Assert.Equal(RuleSetPublicationStatus.Active, publication.Status);
            Assert.Equal("alice", publication.PublishedBy);
            Assert.Equal(ValidRuleSetJson, publication.RuleSetJson);
            Assert.False(string.IsNullOrWhiteSpace(publication.ContentHash));
            var active = await new RuleSetPublicationRepository(context).GetActiveAsync(
                RuleSetScopeType.TestItem,
                "DIM_001");
            Assert.NotNull(active);
            Assert.Equal(publicationId, active!.Id);

            var bindingRepository = new TestItemStandardBindingRepository(context);
            var binding = await bindingRepository.GetByIdAsync(bindingId);
            Assert.NotNull(binding);
            Assert.Equal("DIM_001", binding!.TestItemId.Value);
            Assert.Equal("ISO-12945-2", binding.StandardId!.Value);
            Assert.Null(binding.StandardFamilyId);
            Assert.Equal(10, binding.Priority);
            Assert.Equal(ScopeStatus.Active, binding.Status);
            var requirement = Assert.Single(binding.ExtraParameterRequirements);
            Assert.Equal("WashCycles", requirement.ParamName);
            Assert.Equal(3L, requirement.DefaultValue);
            Assert.Equal("ISO-12945-2", requirement.SourcePreference);
            Assert.True(await bindingRepository.ExistsAsync(
                TestItemId.Create("DIM_001"),
                StandardId.Create("ISO-12945-2"),
                null));

            binding.SetRequirement("WashCycles", true, RequirementMissingPolicy.RequireInput);
            bindingRepository.Update(binding);
            await context.SaveChangesAsync();
            Assert.Equal(clock.UtcNow, binding.UpdatedAtUtc);

            var requirementPolicyRepository = new RequirementPolicyRepository(context);
            var requirementPolicy = await requirementPolicyRepository.GetByIdAsync(requirementPolicyId);
            Assert.NotNull(requirementPolicy);
            Assert.Equal("PreWash", requirementPolicy!.PolicyKey);
            Assert.Equal(publicationId, requirementPolicy.RuleSetPublicationId);
            Assert.True(await requirementPolicyRepository.ExistsByKeyAsync(
                RuleSetScopeType.TestItem,
                "dim_001",
                "PREWASH"));
            requirementPolicy.Update(publicationId, false);
            requirementPolicyRepository.Update(requirementPolicy);
            await context.SaveChangesAsync();

            var applicabilityPolicyRepository = new ApplicabilityPolicyRepository(context);
            var applicabilityPolicy = await applicabilityPolicyRepository.GetByIdAsync(applicabilityPolicyId);
            Assert.NotNull(applicabilityPolicy);
            Assert.Equal("2.0", applicabilityPolicy!.Version);
            Assert.Equal(ApplicabilityOutcome.NotApplicable, applicabilityPolicy.Outcome);
            Assert.True(await applicabilityPolicyRepository.ExistsByKeyVersionAsync(
                RuleSetScopeType.Standard,
                "ISO-12945-2",
                "ExcludeDim",
                "2.0"));
            applicabilityPolicy.ChangeStatus(ScopeStatus.Active);
            applicabilityPolicyRepository.Update(applicabilityPolicy);
            await context.SaveChangesAsync();
        }

        using (var context = new HostDbContext(options, clock))
        {
            var requirementPolicy = await new RequirementPolicyRepository(context).GetByIdAsync(requirementPolicyId);
            Assert.False(requirementPolicy!.IsEnabled);
            Assert.Equal(clock.UtcNow, requirementPolicy.UpdatedAtUtc);

            var applicabilityPolicy = await new ApplicabilityPolicyRepository(context).GetByIdAsync(applicabilityPolicyId);
            Assert.Equal(ScopeStatus.Active, applicabilityPolicy!.Status);

            var binding = await new TestItemStandardBindingRepository(context).GetByIdAsync(bindingId);
            var requirement = Assert.Single(binding!.ExtraParameterRequirements);
            Assert.True(requirement.IsRequired);
            Assert.Equal(RequirementMissingPolicy.RequireInput, requirement.MissingPolicy);
        }
    }

    /// <summary>验证作用域规则集 provider 对引用/Active Global/状态过滤的解析行为。</summary>
    [Fact]
    public async Task ScopedRuleSetProvider_ResolvesActiveAndReferenceSnapshots()
    {
        var databaseName = Guid.NewGuid().ToString("N");
        var options = new DbContextOptionsBuilder<HostDbContext>()
            .UseInMemoryDatabase(databaseName)
            .Options;
        var clock = new MutableClock(new DateTime(2026, 12, 24, 8, 0, 0, DateTimeKind.Utc));

        using var context = new HostDbContext(options, clock);
        var repository = new RuleSetPublicationRepository(context);
        var provider = new ScopedRuleSetProvider(repository);

        Assert.Null(await provider.GetAsync(null));

        var v1 = RuleSetPublication.Create(
            RuleSetScopeType.Global,
            null,
            "1.0.0",
            "1.0",
            ValidRuleSetJson);
        await repository.AddAsync(v1);
        await context.SaveChangesAsync();

        Assert.Null(await provider.GetAsync(null));
        Assert.Null(await provider.GetAsync("Global@1.0.0"));

        v1.Publish(clock.UtcNow, "alice");
        repository.Update(v1);
        await context.SaveChangesAsync();

        var publishedSnapshot = await provider.GetAsync("Global@1.0.0");
        Assert.NotNull(publishedSnapshot);
        Assert.Equal("1.0.0", publishedSnapshot!.Version);
        Assert.Single(publishedSnapshot.Rules);
        Assert.Null(await provider.GetAsync(null));

        v1.Activate(clock.UtcNow, "alice");
        repository.Update(v1);
        await context.SaveChangesAsync();

        var activeSnapshot = await provider.GetAsync(null);
        Assert.NotNull(activeSnapshot);
        Assert.Equal("1.0.0", activeSnapshot!.Version);
        Assert.Equal("R1", activeSnapshot.Rules[0].RuleId);

        var v2 = RuleSetPublication.Create(
            RuleSetScopeType.Global,
            null,
            "2.0.0",
            "1.0",
            ValidRuleSetJson.Replace("1.0.0", "2.0.0"));
        v2.Publish(clock.UtcNow, "alice");
        await repository.AddAsync(v2);
        await context.SaveChangesAsync();

        Assert.Equal("1.0.0", (await provider.GetAsync(null))!.Version);
        Assert.Equal("2.0.0", (await provider.GetAsync("Global@2.0.0"))!.Version);

        var scoped = RuleSetPublication.Create(
            RuleSetScopeType.TestItem,
            "DIM_001",
            "1.0.0",
            "1.0",
            ValidRuleSetJson);
        scoped.Publish(clock.UtcNow, "alice");
        scoped.Activate(clock.UtcNow, "alice");
        await repository.AddAsync(scoped);
        await context.SaveChangesAsync();

        Assert.Equal("1.0.0", (await provider.GetAsync(null))!.Version);
        var scopedSnapshot = await provider.GetAsync("TestItem:DIM_001@1.0.0");
        Assert.NotNull(scopedSnapshot);
        Assert.Equal("1.0.0", scopedSnapshot!.Version);

        v1.Archive();
        repository.Update(v1);
        await context.SaveChangesAsync();
        Assert.Null(await provider.GetAsync(null));
        Assert.Null(await provider.GetAsync("Global@1.0.0"));

        scoped.Archive();
        repository.Update(scoped);
        await context.SaveChangesAsync();
        Assert.Null(await provider.GetAsync("TestItem:DIM_001@1.0.0"));
        Assert.Null(await provider.GetAsync("NoSuch@1.0.0"));
    }

    private sealed class MutableClock : IClock
    {
        public MutableClock(DateTime utcNow) => UtcNow = utcNow;
        public DateTime UtcNow { get; set; }
    }
}
