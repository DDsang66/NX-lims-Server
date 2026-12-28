using Microsoft.EntityFrameworkCore;
using OdmNx.Host.Application.Contracts;
using OdmNx.Host.Application.Interfaces;
using OdmNx.Host.Application.Services;
using OdmNx.Host.Domain.Aggregates.Bindings;
using OdmNx.Host.Domain.Aggregates.Buyers;
using OdmNx.Host.Domain.Aggregates.ParamDefinitions;
using OdmNx.Host.Domain.Aggregates.ParameterScopes;
using OdmNx.Host.Domain.Aggregates.Policies;
using OdmNx.Host.Domain.Aggregates.Publications;
using OdmNx.Host.Domain.Aggregates.TestItems;
using OdmNx.Host.Domain.Enums;
using OdmNx.Host.Domain.ValueObjects;
using OdmNx.Host.Infrastructure.Persistence;
using OdmNx.Host.Infrastructure.Repositories;
using Xunit;

namespace OdmNx.Host.Infrastructure.Tests;

public sealed class ConfigurationReferenceQueryTests
{
    private const string SystemBuyer = "SFL_NGB_10001";
    private const string PillingTestItem = "PFO_008";
    private const string PillingFamily = "ISO-12945";
    private const string PillingStandard = "ISO-12945-1";

    [Fact]
    public async Task ParameterLookup_FindsAllConfiguredReferenceSources()
    {
        await using var env = await Env.CreateAsync();
        var publication = await env.SeedAsync();

        var result = await env.Service.FindAsync(new FindConfigurationReferencesCommand(
            ConfigurationReferenceResourceType.Parameter,
            "pillingcycle"));

        Assert.True(result.IsSuccess, result.Error?.Message);
        var usages = result.Value!.Usages;
        Assert.Contains(usages, edge => edge.SourceType == "TestItem" && edge.SourceKey == PillingTestItem);
        Assert.Contains(usages, edge => edge.SourceType == "StandardFamily" && edge.SourceKey == PillingFamily);
        Assert.Contains(usages, edge => edge.SourceType == "TestItemStandardBinding");
        Assert.Contains(usages, edge => edge.SourceType == "BuyerManualPolicy");
        Assert.Contains(usages, edge => edge.SourceType == "RuleSetPublication" && edge.SourceKey == publication.Reference);
        Assert.Contains(usages, edge => edge.SourceType == "ApplicabilityPolicy" && edge.Field == "TargetKey");
        Assert.Contains(usages, edge => edge.SourceType == "ApplicabilityPolicy" && edge.Field == "ConditionJson");
    }

    [Fact]
    public async Task PublicationAndRuleSetReferenceLookup_FindScopeAndReferenceUsers()
    {
        await using var env = await Env.CreateAsync();
        var publication = await env.SeedAsync();

        var byPublication = await env.Service.FindAsync(new FindConfigurationReferencesCommand(
            ConfigurationReferenceResourceType.RuleSetPublication,
            publication.Reference));
        Assert.True(byPublication.IsSuccess, byPublication.Error?.Message);
        Assert.Contains(byPublication.Value!.Usages, edge => edge.SourceType == "RequirementPolicy");
        Assert.Contains(byPublication.Value!.Usages, edge => edge.SourceType == "BuyerManualPolicy");
        Assert.Contains(byPublication.Value!.Usages, edge => edge.SourceType == "TestItemStandardBinding");

        var byReference = await env.Service.FindAsync(new FindConfigurationReferencesCommand(
            ConfigurationReferenceResourceType.RuleSetReference,
            publication.Reference));
        Assert.True(byReference.IsSuccess, byReference.Error?.Message);
        Assert.Contains(byReference.Value!.Usages, edge => edge.SourceType == "BuyerManualPolicy");
        Assert.Contains(byReference.Value!.Usages, edge => edge.SourceType == "TestItemStandardBinding");

        var byStandard = await env.Service.FindAsync(new FindConfigurationReferencesCommand(
            ConfigurationReferenceResourceType.Standard,
            PillingStandard));
        Assert.True(byStandard.IsSuccess, byStandard.Error?.Message);
        Assert.Contains(byStandard.Value!.Usages, edge => edge.SourceType == "TestItemStandardBinding");
    }

    [Fact]
    public async Task UnknownResourceKey_ReturnsEmptyUsageList()
    {
        await using var env = await Env.CreateAsync();
        var result = await env.Service.FindAsync(new FindConfigurationReferencesCommand(
            ConfigurationReferenceResourceType.Parameter,
            "DoesNotExist"));
        Assert.True(result.IsSuccess, result.Error?.Message);
        Assert.Empty(result.Value!.Usages);
    }

    [Fact]
    public async Task ParameterCatalogUsage_RolesAndFilters()
    {
        await using var env = await Env.CreateAsync();
        await env.SeedAsync();

        var all = await env.Usage.GetOverviewAsync();
        Assert.True(all.IsSuccess, all.Error?.Message);
        Assert.Equal(4, all.Value!.TotalCount);

        var pillingCycle = Assert.Single(all.Value.Items, item => item.ParamName == "PillingCycle");
        Assert.Contains(ParameterUsageRole.LayerOutput, pillingCycle.Roles);
        Assert.Contains(ParameterUsageRole.PolicyDerived, pillingCycle.Roles);
        Assert.Contains(ParameterUsageRole.RequirementOutput, pillingCycle.Roles);
        Assert.Contains(pillingCycle.ProducedBy, item => item.SourceType == "RuleSetPublication");
        Assert.Contains(pillingCycle.ProducedBy, item => item.SourceType == "StandardFamily");
        Assert.Contains(pillingCycle.ProducedBy, item => item.SourceType == "BuyerManualPolicy");
        Assert.Contains(pillingCycle.ConsumedBy, item => item.SourceType == "ApplicabilityPolicy");
        Assert.Contains(pillingCycle.RequiredBy, item => item.TestItemId == PillingTestItem);

        var mode = Assert.Single(all.Value.Items, item => item.ParamName == "Mode");
        Assert.Contains(ParameterUsageRole.ExternalInput, mode.Roles);
        Assert.Contains(mode.ConsumedBy, item => item.SourceType == "RuleSetPublication");
        Assert.Contains(mode.ConsumedBy, item => item.SourceType == "StandardFamily");

        var buyerCode = Assert.Single(all.Value.Items, item => item.ParamName == "BuyerCode");
        Assert.Contains(ParameterUsageRole.Unreferenced, buyerCode.Roles);

        var onlyInputs = await env.Usage.GetOverviewAsync(new ParameterCatalogUsageQuery(Role: "ExternalInput"));
        Assert.True(onlyInputs.IsSuccess);
        Assert.Equal(new[] { "Mode" }, onlyInputs.Value!.Items.Select(item => item.ParamName).ToArray());

        var onlyOutputs = await env.Usage.GetOverviewAsync(new ParameterCatalogUsageQuery(Role: "LayerOutput"));
        Assert.True(onlyOutputs.IsSuccess);
        Assert.Equal(new[] { "PillingCycle" }, onlyOutputs.Value!.Items.Select(item => item.ParamName).ToArray());

        var invalidRole = await env.Usage.GetOverviewAsync(new ParameterCatalogUsageQuery(Role: "Nope"));
        Assert.True(invalidRole.IsFailure);
        Assert.Equal(HostErrorCodes.InvalidRequest, invalidRole.Error!.Code);
    }

    private sealed class Env : IAsyncDisposable
    {
        private Env(
            HostDbContext context,
            ConfigurationReferenceQueryService service,
            ParameterCatalogUsageService usage)
        {
            Context = context;
            Service = service;
            Usage = usage;
        }

        public HostDbContext Context { get; }
        public ConfigurationReferenceQueryService Service { get; }
        public ParameterCatalogUsageService Usage { get; }

        public static Task<Env> CreateAsync()
        {
            var options = new DbContextOptionsBuilder<HostDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
                .Options;
            var context = new HostDbContext(options, new FixedClock(new DateTime(2026, 12, 26, 10, 0, 0, DateTimeKind.Utc)));
            var paramDefinitions = new ParamDefinitionRepository(context);
            var testItems = new TestItemRepository(context);
            var standardFamilies = new StandardFamilyRepository(context);
            var standards = new StandardRepository(context);
            var profiles = new ProcedureProfileRepository(context);
            var buyers = new BuyerRepository(context);
            var publications = new RuleSetPublicationRepository(context);
            var bindings = new TestItemStandardBindingRepository(context);
            var requirementPolicies = new RequirementPolicyRepository(context);
            var applicabilityPolicies = new ApplicabilityPolicyRepository(context);
            var service = new ConfigurationReferenceQueryService(
                testItems,
                standards,
                standardFamilies,
                profiles,
                buyers,
                publications,
                bindings,
                requirementPolicies,
                applicabilityPolicies);
            var usage = new ParameterCatalogUsageService(
                paramDefinitions,
                testItems,
                standards,
                standardFamilies,
                profiles,
                buyers,
                bindings,
                publications,
                requirementPolicies,
                applicabilityPolicies);
            return Task.FromResult(new Env(context, service, usage));
        }

        public async Task<RuleSetPublication> SeedAsync()
        {
            foreach (var (name, type) in new[]
                     {
                         ("PillingCycle", ParamValueType.Number),
                         ("Mode", ParamValueType.String),
                         ("BuyerCode", ParamValueType.String),
                         ("FiberContent", ParamValueType.List)
                     })
            {
                var definition = ParamDefinition.Create(ParamDefinitionId.Create(name), type);
                definition.Activate();
                await Context.AddAsync(definition);
            }

            var testItem = TestItem.Create(
                TestItemId.Create(PillingTestItem),
                "Pilling Resistance",
                "织物起球",
                null,
                TestGroup.Physics,
                true,
                TestItemStatus.Active);
            testItem.AddRequirementGroup("Base", "Base", RequirementGroupRole.Result);
            testItem.SetRequirement("Base", "PillingCycle", true, RequirementMissingPolicy.RequireInput);

            var family = StandardFamily.Create(
                StandardFamilyId.Create(PillingFamily),
                "Pilling Standard Family",
                ruleSetRef: $"StandardFamily:{PillingFamily}@1.0.0",
                status: ScopeStatus.Active);
            family.SetContribution("PillingCycle", isDefaultProducer: true, priority: 10, requiredInputs: new[] { "Mode" });

            var standard = Standard.Create(
                StandardId.Create(PillingStandard),
                "Pilling method",
                StandardFamilyId.Create(PillingFamily),
                status: ScopeStatus.Active);

            var buyer = Buyer.Create(
                BuyerId.Create(SystemBuyer),
                "SFL Buyer",
                status: ScopeStatus.Active);
            buyer.AddManualPolicy(
                "manual-pilling",
                BuyerManualPolicyType.OverrideRuleSet,
                $"StandardFamily:{PillingFamily}@1.0.0",
                targetParameters: new[] { "PillingCycle" });

            var binding = TestItemStandardBinding.Create(
                TestItemId.Create(PillingTestItem),
                StandardId.Create(PillingStandard),
                null,
                supplementRuleSetRef: $"StandardFamily:{PillingFamily}@1.0.0",
                status: ScopeStatus.Active);
            binding.SetRequirement("PillingCycle", true, RequirementMissingPolicy.RequireInput);

            var snapshotJson = """
            {"version":"1.0.0","schemaVersion":"1.0","rules":[{"ruleId":"R-PILL","priority":10,"isActive":true,"stopOnMatch":true,"condition":{"$type":"comparison","left":{"$type":"field","path":"Mode"},"operator":"Equal","right":{"$type":"literal","value":"Washed-Sample Mode"}},"actions":[{"targetParameter":"PillingCycle","value":{"$type":"literal","value":2000}}]}]}
            """;
            var publication = RuleSetPublication.Create(
                RuleSetScopeType.StandardFamily,
                PillingFamily,
                "1.0.0",
                "1.0",
                snapshotJson);

            var requirementPolicy = RequirementPolicy.Create(
                "control-pilling",
                RuleSetScopeType.TestItem,
                PillingTestItem,
                publication.Id);
            var applicabilityPolicy = ApplicabilityPolicy.Create(
                "na-pilling",
                RuleSetScopeType.Global,
                null,
                ApplicabilityTargetType.Parameter,
                "PillingCycle",
                """{"$type":"exists","value":{"$type":"field","path":"PillingCycle"}}""",
                ApplicabilityOutcome.NotApplicable,
                "PILLING_EXCLUDED");

            Context.Add(testItem);
            Context.Add(family);
            Context.Add(standard);
            Context.Add(buyer);
            Context.Add(binding);
            Context.Add(publication);
            Context.Add(requirementPolicy);
            Context.Add(applicabilityPolicy);
            await Context.SaveChangesAsync();
            return publication;
        }

        public ValueTask DisposeAsync() => Context.DisposeAsync();
    }

    private sealed class FixedClock : IClock
    {
        public FixedClock(DateTime utcNow) => UtcNow = utcNow;
        public DateTime UtcNow { get; }
    }
}
