using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using OdmNx.Host.Application.Contracts;
using OdmNx.Host.Application.Exchange;
using OdmNx.Host.Application.Interfaces;
using OdmNx.Host.Application.Services;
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
using OdmNx.ParamEngine.Core.Evaluation;
using OdmNx.ParamEngine.Core.Expressions;
using Xunit;

namespace OdmNx.Host.Infrastructure.Tests;

public sealed class EvaluationInputContractTests
{
    [Fact]
    public async Task GetAsync_ReportsExternalInputsDerivedFieldsHostInjectedGroupsAndWarnings()
    {
        await using var env = await TestEnvironment.CreateAsync();

        var result = await env.Service.GetAsync(new EvaluationInputContractRequestV1
        {
            TestItemId = "PILLING",
            StandardIds = new[] { "MAIN" }
        });

        Assert.True(result.IsSuccess, result.Error?.Message + " " + string.Join("; ", result.Error?.Details ?? Array.Empty<string>()));
        var contract = result.Value!;
        Assert.Equal("PILLING", contract.TestItemId);
        Assert.Contains("TestItem:PILLING@1.0.0", contract.RuleSetReferences);
        Assert.Contains("Standard:MAIN@1.0.0", contract.RuleSetReferences);
        Assert.Contains("Standard:ISO-6330@1.0.0", contract.RuleSetReferences);

        var buyerCode = Field(contract, "BuyerCode");
        Assert.Equal(EvaluationInputFieldSource.ExternalInput, buyerCode.Source);
        Assert.Equal(ParamValueType.String, buyerCode.ValueType);
        Assert.True(buyerCode.ConditionallyRequired);
        Assert.Contains(buyerCode.UsedBy, usage => usage.Contains("RuleSet:TestItem:PILLING@1.0.0"));

        var fiber = Field(contract, "FiberContent");
        Assert.Equal(EvaluationInputFieldSource.ExternalInput, fiber.Source);
        Assert.Equal(ParamValueType.List, fiber.ValueType);
        Assert.True(fiber.ConditionallyRequired);
        var fiberCategory = Field(contract, "FiberContent.Category");
        Assert.Equal(EvaluationInputFieldSource.ExternalInput, fiberCategory.Source);
        Assert.Null(fiberCategory.ValueType);
        Assert.Equal(EvaluationInputFieldSource.ExternalInput, Field(contract, "FiberContent.Percent").Source);

        var washRequired = Field(contract, "WashRequired");
        Assert.Equal(EvaluationInputFieldSource.ExternalInput, washRequired.Source);
        Assert.Equal(ParamValueType.Boolean, washRequired.ValueType);

        var washTemperature = Field(contract, "WashTemperature");
        Assert.Equal(EvaluationInputFieldSource.ExternalInput, washTemperature.Source);
        Assert.Equal(ParamValueType.Number, washTemperature.ValueType);
        Assert.True(washTemperature.Required);

        var menuName = Field(contract, "Manual.SelectedPackage.MenuName");
        Assert.Equal(EvaluationInputFieldSource.HostInjected, menuName.Source);

        var undeclared = Field(contract, "UndeclaredInput");
        Assert.Equal(EvaluationInputFieldSource.ExternalInput, undeclared.Source);
        Assert.Contains(contract.Diagnostics, diagnostic =>
            diagnostic.Code == HostInputContractDiagnosticCodes.FieldUndeclared &&
            string.Equals(diagnostic.Target, "UndeclaredInput", StringComparison.OrdinalIgnoreCase));

        var mode = Field(contract, "Mode");
        Assert.Equal(EvaluationInputFieldSource.PolicyDerived, mode.Source);
        Assert.False(mode.Required);
        Assert.False(mode.ConditionallyRequired);
        Assert.Contains(mode.ProducedBy, producer => producer.Contains("RuleSet:TestItem:PILLING@1.0.0"));

        var pillingGrade = Field(contract, "PillingGrade");
        Assert.Equal(EvaluationInputFieldSource.LayerOutput, pillingGrade.Source);
        Assert.False(pillingGrade.Required);
        Assert.Contains(pillingGrade.ProducedBy, producer => producer.Contains("RuleSet:Standard:MAIN@1.0.0"));

        var washCycles = Field(contract, "WashCycles");
        Assert.Equal(EvaluationInputFieldSource.LayerOutput, washCycles.Source);
        Assert.Contains(washCycles.ProducedBy, producer => producer.Contains("Standard:ISO-6330"));

        var washedGroup = Assert.Single(contract.RequirementGroups, group => group.GroupKey == "Washed");
        Assert.NotNull(washedGroup.ActivationConditionJson);
        Assert.Contains("Mode", washedGroup.ConditionInputs);
        Assert.Contains("WashCycles", washedGroup.RequirementParams);

        var baseGroup = Assert.Single(contract.RequirementGroups, group => group.GroupKey == "Base");
        Assert.Contains("PillingGrade", baseGroup.RequirementParams);
    }

    [Fact]
    public async Task GetAsync_IncludesBuyerPackageItemAndBindingScopedApplicabilityConditions()
    {
        await using var env = await TestEnvironment.CreateAsync(includeScopedPolicies: true);

        var result = await env.Service.GetAsync(new EvaluationInputContractRequestV1
        {
            TestItemId = "PILLING",
            StandardIds = new[] { "MAIN" },
            BuyerId = "BUYER-1",
            PackageSelections = new[] { new EvaluationExchangePackageSelectionInputV1("PKG-1", "L-1") }
        });

        Assert.True(result.IsSuccess, result.Error?.Message);
        var contract = result.Value!;

        var packageField = Field(contract, "PackageScopeInput");
        Assert.Equal(EvaluationInputFieldSource.ExternalInput, packageField.Source);
        Assert.True(packageField.ConditionallyRequired);
        Assert.Contains(packageField.UsedBy, usage =>
            usage.Contains("ApplicabilityPolicy:PackageScopeNa", StringComparison.OrdinalIgnoreCase));

        var bindingField = Field(contract, "BindingScopeInput");
        Assert.Equal(EvaluationInputFieldSource.ExternalInput, bindingField.Source);
        Assert.True(bindingField.ConditionallyRequired);
        Assert.Contains(bindingField.UsedBy, usage =>
            usage.Contains("ApplicabilityPolicy:BindingScopeNa", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task GetAsync_ValidatesRequestAndUnknownEntities()
    {
        await using var env = await TestEnvironment.CreateAsync();

        var wrongVersion = await env.Service.GetAsync(new EvaluationInputContractRequestV1
        {
            ContractVersion = "2.0",
            TestItemId = "PILLING"
        });
        Assert.True(wrongVersion.IsFailure);
        Assert.Equal(HostErrorCodes.InvalidRequest, wrongVersion.Error!.Code);

        var missingItem = await env.Service.GetAsync(new EvaluationInputContractRequestV1
        {
            TestItemId = "MISSING"
        });
        Assert.True(missingItem.IsFailure);
        Assert.Equal(HostErrorCodes.NotFound, missingItem.Error!.Code);
    }

    [Fact]
    public async Task InputContractJson_RoundTripsRequestSuccessAndError()
    {
        await using var env = await TestEnvironment.CreateAsync();
        var contract = (await env.Service.GetAsync(new EvaluationInputContractRequestV1
        {
            TestItemId = "PILLING",
            StandardIds = new[] { "MAIN" }
        })).Value!;

        var requestJson = EvaluationInputContractJson.SerializeRequest(new EvaluationInputContractRequestV1
        {
            TestItemId = "PILLING",
            StandardIds = new[] { "MAIN" },
            BuyerId = null
        });
        var requestResult = EvaluationInputContractJson.DeserializeRequest(requestJson);
        Assert.True(requestResult.IsSuccess, requestResult.Error?.Message);
        Assert.Equal("PILLING", requestResult.Value!.TestItemId);

        var wrongVersion = EvaluationInputContractJson.DeserializeRequest(
            requestJson.Replace("\"contractVersion\":\"1.0\"", "\"contractVersion\":\"2.0\"", StringComparison.Ordinal));
        Assert.True(wrongVersion.IsFailure);
        Assert.Equal(HostErrorCodes.InvalidRequest, wrongVersion.Error!.Code);

        var successJson = EvaluationInputContractJson.SerializeSuccess(contract);
        Assert.Contains("\"success\":true", successJson);
        var success = EvaluationInputContractJson.DeserializeSuccess(successJson);
        Assert.True(success.IsSuccess, success.Error?.Message);
        Assert.Equal("PILLING", success.Value!.TestItemId);
        Assert.Equal(contract.Fields.Count, success.Value.Fields.Count);

        var errorJson = EvaluationInputContractJson.SerializeError(new ApplicationError(
            HostErrorCodes.NotFound,
            "missing",
            new[] { "detail" }));
        var error = EvaluationInputContractJson.DeserializeError(errorJson);
        Assert.True(error.IsSuccess, error.Error?.Message);
        Assert.Equal(HostErrorCodes.NotFound, error.Value!.Code);
        Assert.Equal(new[] { "detail" }, error.Value.Details);
    }

    private static EvaluationInputFieldV1 Field(EvaluationInputContractV1 contract, string path)
        => Assert.Single(contract.Fields, field =>
            string.Equals(field.Path, path, StringComparison.OrdinalIgnoreCase));

    private sealed class TestEnvironment : IAsyncDisposable
    {
        private TestEnvironment(HostDbContext context, EvaluationInputContractService service)
        {
            Context = context;
            Service = service;
        }

        public HostDbContext Context { get; }
        public EvaluationInputContractService Service { get; }

        public static async Task<TestEnvironment> CreateAsync(bool includeScopedPolicies = false)
        {
            var options = new DbContextOptionsBuilder<HostDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
                .Options;
            var clock = new MutableClock(new DateTime(2026, 12, 25, 10, 0, 0, DateTimeKind.Utc));
            var context = new HostDbContext(options, clock);

            var testItems = new TestItemRepository(context);
            var standards = new StandardRepository(context);
            var families = new StandardFamilyRepository(context);
            var buyers = new BuyerRepository(context);
            var bindings = new TestItemStandardBindingRepository(context);
            var publications = new RuleSetPublicationRepository(context);
            var requirementPolicies = new RequirementPolicyRepository(context);
            var applicabilityPolicies = new ApplicabilityPolicyRepository(context);
            var paramDefinitions = new ParamDefinitionRepository(context);

            await AddDefinitionAsync(paramDefinitions, "BuyerCode", ParamValueType.String);
            await AddDefinitionAsync(paramDefinitions, "FiberContent", ParamValueType.List);
            await AddDefinitionAsync(paramDefinitions, "WashRequired", ParamValueType.Boolean);
            await AddDefinitionAsync(paramDefinitions, "Mode", ParamValueType.String);
            await AddDefinitionAsync(paramDefinitions, "PillingGrade", ParamValueType.String);
            await AddDefinitionAsync(paramDefinitions, "WashCycles", ParamValueType.Number);
            await AddDefinitionAsync(paramDefinitions, "WashTemperature", ParamValueType.Number);
            await context.SaveChangesAsync();

            var item = TestItem.Create(
                TestItemId.Create("PILLING"),
                "Pilling Resistance",
                "抗起球",
                null,
                TestGroup.Physics,
                status: TestItemStatus.Active);
            item.AddRequirementGroup("Base");
            item.AddRequirement("Base", "PillingGrade", isRequired: true, missingPolicy: RequirementMissingPolicy.RequireInput);
            ConditionNode activation = new ComparisonNode(
                new FieldExpression("Mode"),
                ComparisonOperator.Equal,
                new LiteralExpression("Washed-Sample Mode"));
            item.AddRequirementGroup(
                "Washed",
                "洗后样",
                RequirementGroupRole.Preparation,
                JsonSerializer.Serialize(activation, CoreRuleSetJson.Options),
                new[] { "PreWashProcedure" });
            item.AddRequirement("Washed", "WashCycles", isRequired: true, missingPolicy: RequirementMissingPolicy.RequireInput);
            await testItems.AddAsync(item);

            var main = Standard.Create(
                StandardId.Create("MAIN"),
                "Main pilling method",
                ruleSetRef: "Standard:MAIN@1.0.0",
                status: ScopeStatus.Active);
            main.SetContribution("PillingGrade", isDefaultProducer: true, priority: 10);
            await standards.AddAsync(main);

            var wash = Standard.Create(
                StandardId.Create("ISO-6330"),
                "Washing procedure",
                ruleSetRef: "Standard:ISO-6330@1.0.0",
                status: ScopeStatus.Active,
                providedCapabilities: new[] { "PreWashProcedure" });
            wash.SetContribution(
                "WashCycles",
                isDefaultProducer: true,
                priority: 10,
                requiredInputs: new[] { "WashTemperature" });
            await standards.AddAsync(wash);

            var policySnapshot = Snapshot("1.0.0", new RuleDefinition
            {
                RuleId = "R-MODE",
                Priority = 10,
                Condition = new AndNode(new ConditionNode[]
                {
                    new ComparisonNode(new FieldExpression("BuyerCode"), ComparisonOperator.Equal, new LiteralExpression("SFL_NGB_10001")),
                    new ComparisonNode(new FieldExpression("WashRequired"), ComparisonOperator.Equal, new LiteralExpression(true))
                }),
                Actions = new[] { new AssignAction { TargetParameter = "Mode", Value = new LiteralExpression("Washed-Sample Mode") } }
            });
            var policyPublication = await AddPublicationAsync(
                context,
                publications,
                clock,
                RuleSetScopeType.TestItem,
                "PILLING",
                "1.0.0",
                policySnapshot);
            var policy = RequirementPolicy.Create(
                "PillingModePolicy",
                RuleSetScopeType.TestItem,
                "PILLING",
                policyPublication.Id,
                isEnabled: true);
            policy.ChangeStatus(ScopeStatus.Active);
            await requirementPolicies.AddAsync(policy);

            var fiberCondition = new AnyNode(
                new FieldExpression("FiberContent"),
                "f",
                new AndNode(new ConditionNode[]
                {
                    new ComparisonNode(new FieldExpression("f.Category"), ComparisonOperator.Equal, new LiteralExpression("Plant")),
                    new ComparisonNode(new FieldExpression("f.Percent"), ComparisonOperator.GreaterThan, new LiteralExpression(0))
                }));
            var mainSnapshot = Snapshot("1.0.0", new RuleDefinition
            {
                RuleId = "R-MAIN",
                Priority = 10,
                Condition = new AndNode(new ConditionNode[]
                {
                    new ComparisonNode(new FieldExpression("BuyerCode"), ComparisonOperator.Equal, new LiteralExpression("SFL_NGB_10001")),
                    new ComparisonNode(new FieldExpression("Manual.SelectedPackage.MenuName"), ComparisonOperator.Equal, new LiteralExpression("Knit Package")),
                    fiberCondition,
                    new ExistsNode(new FieldExpression("UndeclaredInput"))
                }),
                Actions = new[] { new AssignAction { TargetParameter = "PillingGrade", Value = new LiteralExpression("Washed4") } }
            });
            await AddPublicationAsync(
                context,
                publications,
                clock,
                RuleSetScopeType.Standard,
                "MAIN",
                "1.0.0",
                mainSnapshot);

            var washSnapshot = Snapshot("1.0.0", new RuleDefinition
            {
                RuleId = "R-WASH",
                Priority = 10,
                Condition = new ExistsNode(new FieldExpression("BuyerCode")),
                Actions = new[] { new AssignAction { TargetParameter = "WashCycles", Value = new LiteralExpression(5) } }
            });
            await AddPublicationAsync(
                context,
                publications,
                clock,
                RuleSetScopeType.Standard,
                "ISO-6330",
                "1.0.0",
                washSnapshot);

            if (includeScopedPolicies)
            {
                var buyer = Buyer.Create(BuyerId.Create("BUYER-1"), "Scoped Policy Buyer", status: ScopeStatus.Active);
                buyer.AddPackage(BuyerPackageId.Create("PKG-1"), "Package", "P", "1.0", ScopeStatus.Active);
                buyer.AddPackageLine(
                    BuyerPackageId.Create("PKG-1"),
                    BuyerPackageLineId.Create("L-1"),
                    testItemId: TestItemId.Create("PILLING"),
                    priority: 10);
                await buyers.AddAsync(buyer);

                var binding = TestItemStandardBinding.Create(
                    TestItemId.Create("PILLING"),
                    StandardId.Create("MAIN"),
                    null,
                    status: ScopeStatus.Active);
                await bindings.AddAsync(binding);

                ConditionNode packageCondition = new ExistsNode(new FieldExpression("PackageScopeInput"));
                var packagePolicy = ApplicabilityPolicy.Create(
                    "PackageScopeNa",
                    RuleSetScopeType.BuyerPackageItem,
                    "PKG-1:L-1",
                    ApplicabilityTargetType.Parameter,
                    "PillingGrade",
                    JsonSerializer.Serialize(packageCondition, CoreRuleSetJson.Options),
                    ApplicabilityOutcome.NotApplicable,
                    "PACKAGE_SCOPE_NA",
                    "Package scope input condition.",
                    "1.0");
                packagePolicy.ChangeStatus(ScopeStatus.Active);
                await applicabilityPolicies.AddAsync(packagePolicy);

                ConditionNode bindingCondition = new ExistsNode(new FieldExpression("BindingScopeInput"));
                var bindingPolicy = ApplicabilityPolicy.Create(
                    "BindingScopeNa",
                    RuleSetScopeType.TestItemStandardBinding,
                    "PILLING:MAIN",
                    ApplicabilityTargetType.Parameter,
                    "PillingGrade",
                    JsonSerializer.Serialize(bindingCondition, CoreRuleSetJson.Options),
                    ApplicabilityOutcome.NotApplicable,
                    "BINDING_SCOPE_NA",
                    "Binding scope input condition.",
                    "1.0");
                bindingPolicy.ChangeStatus(ScopeStatus.Active);
                await applicabilityPolicies.AddAsync(bindingPolicy);
            }

            await context.SaveChangesAsync();

            var service = new EvaluationInputContractService(
                testItems,
                standards,
                families,
                buyers,
                bindings,
                publications,
                requirementPolicies,
                applicabilityPolicies,
                paramDefinitions,
                new CapabilityProviderCatalog(context));
            return new TestEnvironment(context, service);
        }

        public ValueTask DisposeAsync() => Context.DisposeAsync();
    }

    private static async Task AddDefinitionAsync(
        ParamDefinitionRepository repository,
        string name,
        ParamValueType type)
    {
        var definition = ParamDefinition.Create(ParamDefinitionId.Create(name), type);
        definition.Activate();
        await repository.AddAsync(definition);
    }

    private static RuleSetSnapshot Snapshot(string version, params RuleDefinition[] rules)
        => new() { Version = version, SchemaVersion = RuleSetSnapshot.CurrentSchemaVersion, Rules = rules };

    private static async Task<RuleSetPublication> AddPublicationAsync(
        HostDbContext context,
        RuleSetPublicationRepository repository,
        MutableClock clock,
        RuleSetScopeType scopeType,
        string scopeKey,
        string version,
        RuleSetSnapshot snapshot)
    {
        var publication = RuleSetPublication.Create(
            scopeType,
            scopeKey,
            version,
            "1.0",
            JsonSerializer.Serialize(snapshot, CoreRuleSetJson.Options));
        publication.Publish(clock.UtcNow, "seed");
        publication.Activate(clock.UtcNow, "seed");
        await repository.AddAsync(publication);
        await context.SaveChangesAsync();
        return publication;
    }

    private sealed class MutableClock : IClock
    {
        public MutableClock(DateTime utcNow) => UtcNow = utcNow;
        public DateTime UtcNow { get; set; }
    }
}
