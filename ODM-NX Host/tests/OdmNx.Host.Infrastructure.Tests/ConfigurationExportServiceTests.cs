using Microsoft.EntityFrameworkCore;
using OdmNx.Host.Application.Contracts;
using OdmNx.Host.Application.Interfaces;
using OdmNx.Host.Application.Services;
using OdmNx.Host.Domain.Aggregates.Authoring;
using OdmNx.Host.Domain.Aggregates.Bindings;
using OdmNx.Host.Domain.Aggregates.Buyers;
using OdmNx.Host.Domain.Aggregates.ParameterScopes;
using OdmNx.Host.Domain.Aggregates.ParamDefinitions;
using OdmNx.Host.Domain.Aggregates.Policies;
using OdmNx.Host.Domain.Aggregates.Publications;
using OdmNx.Host.Domain.Aggregates.TestItems;
using OdmNx.Host.Domain.Enums;
using OdmNx.Host.Domain.ValueObjects;
using OdmNx.Host.Infrastructure.Persistence;
using OdmNx.Host.Infrastructure.Repositories;
using Xunit;

namespace OdmNx.Host.Infrastructure.Tests;

public sealed class ConfigurationExportServiceTests
{
    [Fact]
    public async Task Export_ReturnsAllConfigurationSectionsAndReadableJson()
    {
        await using var env = await Env.CreateAsync();
        await env.SeedAsync();

        var result = await env.Service.ExportAsync();
        Assert.True(result.IsSuccess, result.Error?.Message);
        var bundle = result.Value!;
        Assert.Equal("1.0", bundle.ExportVersion);
        Assert.Single(bundle.ParamDefinitions);
        Assert.Single(bundle.TestItems);
        Assert.Single(bundle.StandardFamilies);
        Assert.Single(bundle.Standards);
        Assert.Single(bundle.ProcedureProfiles);
        Assert.Single(bundle.Buyers);
        var binding = Assert.Single(bundle.Bindings);
        Assert.Single(binding.ExtraParameterRequirements);
        Assert.Single(binding.CapabilityBindings);
        Assert.Single(bundle.RequirementPolicies);
        Assert.Single(bundle.ApplicabilityPolicies);
        var publication = Assert.Single(bundle.RuleSetPublications);
        Assert.Equal("StandardFamily:ISO-12945@1.0.0", publication.Reference);
        Assert.NotNull(publication.AuthoringSource);
        Assert.Equal(AuthoringSourceFormat.Dsl, publication.AuthoringSource!.Format);

        var json = ConfigurationExportJson.Serialize(bundle);
        Assert.Contains("\"exportVersion\": \"1.0\"", json);
        Assert.Contains("\"paramName\": \"PillingCycle\"", json);
        Assert.Contains("\"format\": \"Dsl\"", json);
    }

    private sealed class Env : IAsyncDisposable
    {
        private Env(HostDbContext context, ConfigurationExportService service)
        {
            Context = context;
            Service = service;
        }

        public HostDbContext Context { get; }
        public ConfigurationExportService Service { get; }

        public static Task<Env> CreateAsync()
        {
            var options = new DbContextOptionsBuilder<HostDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
                .Options;
            var context = new HostDbContext(options, new FixedClock(new DateTime(2026, 12, 26, 12, 0, 0, DateTimeKind.Utc)));
            var service = new ConfigurationExportService(
                new ParamDefinitionRepository(context),
                new TestItemRepository(context),
                new StandardFamilyRepository(context),
                new StandardRepository(context),
                new ProcedureProfileRepository(context),
                new BuyerRepository(context),
                new TestItemStandardBindingRepository(context),
                new RequirementPolicyRepository(context),
                new ApplicabilityPolicyRepository(context),
                new RuleSetPublicationRepository(context),
                new RuleSetAuthoringDocumentRepository(context),
                new FixedClock(new DateTime(2026, 12, 26, 12, 0, 0, DateTimeKind.Utc)));
            return Task.FromResult(new Env(context, service));
        }

        public async Task SeedAsync()
        {
            var param = ParamDefinition.Create(
                ParamDefinitionId.Create("PillingCycle"),
                ParamValueType.Number,
                "Pilling Cycle",
                null,
                "revs");
            param.Activate();

            var testItem = TestItem.Create(
                TestItemId.Create("PFO_008"),
                "Pilling Resistance",
                "织物起球",
                null,
                TestGroup.Physics,
                true,
                TestItemStatus.Active);
            testItem.AddRequirementGroup("Base", "Base", RequirementGroupRole.Result);
            testItem.SetRequirement("Base", "PillingCycle", true, RequirementMissingPolicy.RequireInput);

            var family = StandardFamily.Create(
                StandardFamilyId.Create("ISO-12945"),
                "Pilling Standard Family",
                ruleSetRef: "StandardFamily:ISO-12945@1.0.0",
                status: ScopeStatus.Active);
            family.SetContribution("PillingCycle", isDefaultProducer: true, priority: 10);

            var standard = Standard.Create(
                StandardId.Create("ISO-12945-1"),
                "Pilling method",
                StandardFamilyId.Create("ISO-12945"),
                status: ScopeStatus.Active);

            var profile = ProcedureProfile.Create(
                ProcedureProfileId.Create("PP-01"),
                "Equipment Profile",
                status: ScopeStatus.Active);
            profile.SetContribution("PillingCycle", isDefaultProducer: false, priority: 20);

            var buyer = Buyer.Create(
                BuyerId.Create("SFL_NGB_10001"),
                "SFL Buyer",
                status: ScopeStatus.Active);
            buyer.AddPackage(BuyerPackageId.Create("PKG-WOVEN"), "Woven Package", "W", "1.0", ScopeStatus.Active);
            buyer.AddPackageLine(
                BuyerPackageId.Create("PKG-WOVEN"),
                BuyerPackageLineId.Create("L-W"),
                TestItemId.Create("PFO_008"),
                null,
                StandardId.Create("ISO-12945-1"),
                "StandardFamily:ISO-12945@1.0.0",
                10,
                false,
                null);
            buyer.AddManualPolicy(
                "manual-pilling",
                BuyerManualPolicyType.OverrideRuleSet,
                "StandardFamily:ISO-12945@1.0.0",
                targetParameters: new[] { "PillingCycle" });

            var binding = TestItemStandardBinding.Create(
                TestItemId.Create("PFO_008"),
                StandardId.Create("ISO-12945-1"),
                null,
                supplementRuleSetRef: "StandardFamily:ISO-12945@1.0.0",
                status: ScopeStatus.Active,
                capabilityBindings: new[] { new CapabilityProviderBinding("WashProvider", "Standard:ISO-6330") });
            binding.SetRequirement("PillingCycle", true, RequirementMissingPolicy.RequireInput);

            var snapshotJson = """
            {"version":"1.0.0","schemaVersion":"1.0","rules":[{"ruleId":"R-PILL","priority":10,"isActive":true,"stopOnMatch":true,"condition":{"$type":"exists","value":{"$type":"field","path":"Mode"}},"actions":[{"targetParameter":"PillingCycle","value":{"$type":"literal","value":2000}}]}]}
            """;
            var publication = RuleSetPublication.Create(
                RuleSetScopeType.StandardFamily,
                "ISO-12945",
                "1.0.0",
                "1.0",
                snapshotJson);
            var document = RuleSetAuthoringDocument.Create(
                publication.Id,
                AuthoringSourceFormat.Dsl,
                "ruleset version \"1.0.0\" schemaVersion \"1.0\"\nrule R-PILL priority 10 when exists(Mode) then { PillingCycle = 2000 }");

            var requirementPolicy = RequirementPolicy.Create(
                "pfo-control",
                RuleSetScopeType.TestItem,
                "PFO_008",
                publication.Id);
            var applicabilityPolicy = ApplicabilityPolicy.Create(
                "pfo-na",
                RuleSetScopeType.Global,
                null,
                ApplicabilityTargetType.Parameter,
                "PillingCycle",
                """{"$type":"exists","value":{"$type":"field","path":"Mode"}}""",
                ApplicabilityOutcome.NotApplicable,
                "PILLING_EXCLUDED");

            Context.Add(param);
            Context.Add(testItem);
            Context.Add(family);
            Context.Add(standard);
            Context.Add(profile);
            Context.Add(buyer);
            Context.Add(binding);
            Context.Add(publication);
            Context.Add(document);
            Context.Add(requirementPolicy);
            Context.Add(applicabilityPolicy);
            await Context.SaveChangesAsync();
        }

        public ValueTask DisposeAsync() => Context.DisposeAsync();
    }

    private sealed class FixedClock : IClock
    {
        public FixedClock(DateTime utcNow) => UtcNow = utcNow;
        public DateTime UtcNow { get; }
    }
}
