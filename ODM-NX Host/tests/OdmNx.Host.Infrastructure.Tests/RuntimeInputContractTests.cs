using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using OdmNx.Host.Application.Contracts;
using OdmNx.Host.Application.Exchange;
using OdmNx.Host.Application.Interfaces;
using OdmNx.Host.Application.Orchestration;
using OdmNx.Host.Application.Services;
using OdmNx.Host.Domain.Aggregates.Bindings;
using OdmNx.Host.Domain.Aggregates.Buyers;
using OdmNx.Host.Domain.Aggregates.ParameterScopes;
using OdmNx.Host.Domain.Aggregates.ParamDefinitions;
using OdmNx.Host.Domain.Aggregates.Policies;
using OdmNx.Host.Domain.Aggregates.Publications;
using OdmNx.Host.Domain.Aggregates.TestItems;
using OdmNx.Host.Domain.Enums;
using OdmNx.Host.Domain.Primitives;
using OdmNx.Host.Domain.ValueObjects;
using OdmNx.Host.Infrastructure.Persistence;
using OdmNx.Host.Infrastructure.Providers;
using OdmNx.Host.Infrastructure.Repositories;
using OdmNx.ParamEngine.Application.Evaluation;
using OdmNx.ParamEngine.Core.Evaluation;
using OdmNx.ParamEngine.Core.Expressions;
using Xunit;

namespace OdmNx.Host.Infrastructure.Tests;

public sealed class RuntimeInputContractTests
{
    [Fact]
    public async Task GetAsync_OnlyItemStandardBuyer_AutoResolvesPackageAndExposesPendingFields()
    {
        await using var env = await TestEnvironment.CreateAsync();

        var result = await env.RuntimeService.GetAsync(new RuntimeInputContractRequestV1
        {
            TestItemId = "RT-ITEM",
            StandardIds = new[] { "MAIN" },
            BuyerId = "BUYER-1"
        });

        Assert.True(result.IsSuccess, result.Error?.Message + " " + string.Join("; ", result.Error?.Details ?? Array.Empty<string>()));
        var contract = result.Value!;
        Assert.Equal(RuntimeInputContractStatus.RequiresInput, contract.ResolutionStatus);
        Assert.Equal("RT-ITEM", contract.TestItemId);
        Assert.Single(contract.PackageSelections);
        var package = contract.PackageSelections[0];
        Assert.Equal("PKG-1", package.PackageId);
        Assert.Equal("L-1", package.PackageLineId);
        Assert.Equal("BuyerPackageDefault", package.SelectedBy);

        var buyerCode = Field(contract, "BuyerCode");
        Assert.True(buyerCode.Provided);
        Assert.False(buyerCode.NeedsInput);

        var washRequired = Field(contract, "WashRequired");
        Assert.Equal(EvaluationInputFieldSource.ExternalInput, washRequired.Source);
        Assert.True(washRequired.ConditionallyRequired);
        Assert.False(washRequired.Provided);
        Assert.True(washRequired.NeedsInput);

        var fiber = Field(contract, "FiberContent");
        Assert.True(fiber.NeedsInput);

        var washTemperature = Field(contract, "WashTemperature");
        Assert.True(washTemperature.Required);
        Assert.True(washTemperature.NeedsInput);

        Assert.Contains("WashRequired", contract.PendingInputs);
        Assert.Contains("FiberContent", contract.PendingInputs);
        Assert.Contains("WashTemperature", contract.PendingInputs);
        Assert.DoesNotContain("BuyerCode", contract.PendingInputs);

        Assert.Empty(contract.ControlOutputs);
        var baseGroup = Assert.Single(contract.RequirementGroups, group => group.GroupKey == "Base");
        Assert.Equal(RuntimeRequirementGroupActivationStatus.Active, baseGroup.ActivationStatus);
        var washedGroup = Assert.Single(contract.RequirementGroups, group => group.GroupKey == "Washed");
        Assert.Equal(RuntimeRequirementGroupActivationStatus.Unknown, washedGroup.ActivationStatus);
        Assert.Contains("Mode", washedGroup.ConditionInputs);
        Assert.Contains("WashCycles", washedGroup.RequirementParams);
        Assert.DoesNotContain("Washed", contract.ActiveRequirementGroups);
    }

    [Fact]
    public async Task GetAsync_WithInputs_ExecutesControlLayerActivatesGroupAndResolvesFields()
    {
        await using var env = await TestEnvironment.CreateAsync();
        var inputs = CompleteInputs();

        var result = await env.RuntimeService.GetAsync(new RuntimeInputContractRequestV1
        {
            TestItemId = "RT-ITEM",
            StandardIds = new[] { "MAIN" },
            BuyerId = "BUYER-1",
            Inputs = inputs
        });

        Assert.True(result.IsSuccess, result.Error?.Message + " " + string.Join("; ", result.Error?.Details ?? Array.Empty<string>()));
        var contract = result.Value!;
        Assert.Equal(RuntimeInputContractStatus.Resolved, contract.ResolutionStatus);
        Assert.True(
            contract.ApplicabilityOutcome is EvaluationOutcome.Completed or EvaluationOutcome.ForcedCompleted or EvaluationOutcome.PartiallyNotApplicable,
            $"unexpected applicability outcome: {contract.ApplicabilityOutcome}");
        Assert.Equal("Washed-Sample Mode", contract.ControlOutputs["Mode"]);
        Assert.Contains("Base", contract.ActiveRequirementGroups);
        Assert.Contains("Washed", contract.ActiveRequirementGroups);
        var washedGroup = Assert.Single(contract.RequirementGroups, group => group.GroupKey == "Washed");
        Assert.Equal(RuntimeRequirementGroupActivationStatus.Active, washedGroup.ActivationStatus);
        Assert.Empty(contract.PendingInputs);
        Assert.All(
            contract.Fields.Where(field => field.Source == EvaluationInputFieldSource.ExternalInput),
            field => Assert.True(field.Provided, $"expected provider input field '{field.Path}'"));
        Assert.Empty(contract.SelectionRequirements);
    }

    [Fact]
    public async Task GetAsync_MissingRequiredContributionInput_StillComputesControlLayerAndExposesField()
    {
        await using var env = await TestEnvironment.CreateAsync();
        var inputs = CompleteInputs();
        inputs.Remove("WashTemperature");

        var result = await env.RuntimeService.GetAsync(new RuntimeInputContractRequestV1
        {
            TestItemId = "RT-ITEM",
            StandardIds = new[] { "MAIN" },
            BuyerId = "BUYER-1",
            Inputs = inputs
        });

        Assert.True(result.IsSuccess, result.Error?.Message + " " + string.Join("; ", result.Error?.Details ?? Array.Empty<string>()));
        var contract = result.Value!;
        Assert.Equal(RuntimeInputContractStatus.RequiresInput, contract.ResolutionStatus);
        Assert.Equal("Washed-Sample Mode", contract.ControlOutputs["Mode"]);
        Assert.Contains("Washed", contract.ActiveRequirementGroups);
        var washedGroup = Assert.Single(contract.RequirementGroups, group => group.GroupKey == "Washed");
        Assert.Equal(RuntimeRequirementGroupActivationStatus.Active, washedGroup.ActivationStatus);
        Assert.Contains("WashTemperature", contract.PendingInputs);
        var washTemperature = Field(contract, "WashTemperature");
        Assert.True(washTemperature.NeedsInput);
        Assert.False(washTemperature.Provided);
        Assert.Contains(contract.Diagnostics, diagnostic =>
            diagnostic.Code == HostRuntimeInputContractDiagnosticCodes.ResolutionBlocked);
    }

    [Fact]
    public async Task GetAsync_MultiplePackages_ReturnsPackageSelectionRequirementThenResolvesExplicitChoice()
    {
        await using var env = await TestEnvironment.CreateAsync(addSecondPackage: true);

        var pending = await env.RuntimeService.GetAsync(new RuntimeInputContractRequestV1
        {
            TestItemId = "RT-ITEM",
            StandardIds = new[] { "MAIN" },
            BuyerId = "BUYER-1"
        });

        Assert.True(pending.IsSuccess, pending.Error?.Message);
        var pendingContract = pending.Value!;
        Assert.Equal(RuntimeInputContractStatus.RequiresSelection, pendingContract.ResolutionStatus);
        var requirement = Assert.Single(pendingContract.SelectionRequirements);
        Assert.Equal(RuntimeSelectionRequirementKind.PackageSelection, requirement.Kind);
        Assert.Equal(2, requirement.Options.Count);
        Assert.Contains(requirement.Options, option => option.Value == "PKG-1" && option.LineId == "L-1");
        Assert.Contains(requirement.Options, option => option.Value == "PKG-2" && option.LineId == "L-1");
        Assert.Contains(pendingContract.Diagnostics, diagnostic =>
            diagnostic.Code == HostRuntimeInputContractDiagnosticCodes.PackageSelectionRequired);
        Assert.Contains(pendingContract.PendingInputs, path => path == "WashRequired");

        var resolved = await env.RuntimeService.GetAsync(new RuntimeInputContractRequestV1
        {
            TestItemId = "RT-ITEM",
            StandardIds = new[] { "MAIN" },
            BuyerId = "BUYER-1",
            PackageSelections = new[] { new EvaluationExchangePackageSelectionInputV1("PKG-2", "L-1") }
        });

        Assert.True(resolved.IsSuccess, resolved.Error?.Message);
        Assert.Equal(RuntimeInputContractStatus.RequiresInput, resolved.Value!.ResolutionStatus);
        Assert.Single(resolved.Value.PackageSelections);
        Assert.Equal("PKG-2", resolved.Value.PackageSelections[0].PackageId);
        Assert.Equal("Explicit", resolved.Value.PackageSelections[0].SelectedBy);
        Assert.Empty(resolved.Value.SelectionRequirements);
    }

    [Fact]
    public async Task GetAsync_CapabilityProviderConflict_ReturnsCapabilitySelectionRequirement()
    {
        await using var env = await TestEnvironment.CreateAsync(addSecondCapabilityProvider: true);

        var pending = await env.RuntimeService.GetAsync(new RuntimeInputContractRequestV1
        {
            TestItemId = "RT-ITEM",
            StandardIds = new[] { "MAIN" },
            BuyerId = "BUYER-1",
            Inputs = CompleteInputs()
        });

        Assert.True(pending.IsSuccess, pending.Error?.Message);
        var contract = pending.Value!;
        Assert.Equal(RuntimeInputContractStatus.RequiresSelection, contract.ResolutionStatus);
        var requirement = Assert.Single(contract.SelectionRequirements);
        Assert.Equal(RuntimeSelectionRequirementKind.CapabilityProvider, requirement.Kind);
        Assert.Equal("PreWashProcedure", requirement.Target);
        Assert.Equal(2, requirement.Options.Count);
        Assert.Contains(requirement.Options, option => option.Value == "Standard:ISO-6330");
        Assert.Contains(requirement.Options, option => option.Value == "Standard:AATCC-135");
        Assert.Contains(contract.Diagnostics, diagnostic =>
            diagnostic.Code == HostRuntimeInputContractDiagnosticCodes.CapabilitySelectionRequired);
        Assert.Equal("Washed-Sample Mode", contract.ControlOutputs["Mode"]);

        var resolved = await env.RuntimeService.GetAsync(new RuntimeInputContractRequestV1
        {
            TestItemId = "RT-ITEM",
            StandardIds = new[] { "MAIN" },
            BuyerId = "BUYER-1",
            Inputs = CompleteInputs(),
            CapabilitySelections = new[]
            {
                new EvaluationExchangeCapabilitySelectionInputV1("PreWashProcedure", "Standard:ISO-6330")
            }
        });

        Assert.True(resolved.IsSuccess, resolved.Error?.Message + " " + string.Join("; ", resolved.Error?.Details ?? Array.Empty<string>()));
        Assert.Equal(RuntimeInputContractStatus.Resolved, resolved.Value!.ResolutionStatus);
        Assert.Empty(resolved.Value.SelectionRequirements);
    }

    [Fact]
    public async Task RuntimeInputContractJson_RoundTripsRequestSuccessAndError()
    {
        await using var env = await TestEnvironment.CreateAsync();
        var contract = (await env.RuntimeService.GetAsync(new RuntimeInputContractRequestV1
        {
            TestItemId = "RT-ITEM",
            StandardIds = new[] { "MAIN" },
            BuyerId = "BUYER-1",
            Inputs = CompleteInputs()
        })).Value!;

        var requestJson = RuntimeInputContractJson.SerializeRequest(new RuntimeInputContractRequestV1
        {
            TestItemId = "RT-ITEM",
            StandardIds = new[] { "MAIN" },
            BuyerId = "BUYER-1",
            Inputs = CompleteInputs()
        });
        var requestResult = RuntimeInputContractJson.DeserializeRequest(requestJson);
        Assert.True(requestResult.IsSuccess, requestResult.Error?.Message);
        Assert.Equal("RT-ITEM", requestResult.Value!.TestItemId);

        var wrongVersion = RuntimeInputContractJson.DeserializeRequest(
            requestJson.Replace("\"contractVersion\":\"1.0\"", "\"contractVersion\":\"2.0\"", StringComparison.Ordinal));
        Assert.True(wrongVersion.IsFailure);
        Assert.Equal(HostErrorCodes.InvalidRequest, wrongVersion.Error!.Code);

        var successJson = RuntimeInputContractJson.SerializeSuccess(contract);
        Assert.Contains("\"success\":true", successJson);
        var success = RuntimeInputContractJson.DeserializeSuccess(successJson);
        Assert.True(success.IsSuccess, success.Error?.Message);
        Assert.Equal(contract.ResolutionStatus, success.Value!.ResolutionStatus);
        Assert.Equal(contract.PendingInputs.Count, success.Value.PendingInputs.Count);

        var errorJson = RuntimeInputContractJson.SerializeError(new ApplicationError(
            HostErrorCodes.NotFound,
            "missing",
            new[] { "detail" }));
        var error = RuntimeInputContractJson.DeserializeError(errorJson);
        Assert.True(error.IsSuccess, error.Error?.Message);
        Assert.Equal(HostErrorCodes.NotFound, error.Value!.Code);
    }

    private static Dictionary<string, object?> CompleteInputs()
        => new(StringComparer.OrdinalIgnoreCase)
        {
            ["WashRequired"] = true,
            ["FiberContent"] = new List<object?> { new Dictionary<string, object?> { ["Category"] = "Plant", ["Percent"] = 100 } },
            ["WashTemperature"] = 40
        };

    private static RuntimeInputFieldV1 Field(RuntimeInputContractV1 contract, string path)
        => Assert.Single(contract.Fields, field =>
            string.Equals(field.Path, path, StringComparison.OrdinalIgnoreCase));

    private sealed class TestEnvironment : IAsyncDisposable
    {
        private TestEnvironment(HostDbContext context, RuntimeInputContractService runtimeService)
        {
            Context = context;
            RuntimeService = runtimeService;
        }

        public HostDbContext Context { get; }
        public RuntimeInputContractService RuntimeService { get; }

        public static async Task<TestEnvironment> CreateAsync(
            bool addSecondPackage = false,
            bool addSecondCapabilityProvider = false)
        {
            var options = new DbContextOptionsBuilder<HostDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
                .Options;
            var clock = new MutableClock(new DateTime(2026, 12, 28, 10, 0, 0, DateTimeKind.Utc));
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
            await AddDefinitionAsync(paramDefinitions, "WashRequired", ParamValueType.Boolean);
            await AddDefinitionAsync(paramDefinitions, "FiberContent", ParamValueType.List);
            await AddDefinitionAsync(paramDefinitions, "WashTemperature", ParamValueType.Number);
            await AddDefinitionAsync(paramDefinitions, "Mode", ParamValueType.String);
            await AddDefinitionAsync(paramDefinitions, "WashCycles", ParamValueType.Number);
            await AddDefinitionAsync(paramDefinitions, "PillingGrade", ParamValueType.String);

            var item = TestItem.Create(
                TestItemId.Create("RT-ITEM"),
                "Runtime Contract Test Item",
                "运行时契约测试项",
                null,
                TestGroup.Physics,
                status: TestItemStatus.Active);
            item.AddRequirementGroup("Base");
            item.AddRequirement("Base", "PillingGrade", isRequired: true, missingPolicy: RequirementMissingPolicy.RequireInput);
            ConditionNode modeActivation = new ComparisonNode(
                new FieldExpression("Mode"),
                ComparisonOperator.Equal,
                new LiteralExpression("Washed-Sample Mode"));
            item.AddRequirementGroup(
                "Washed",
                "洗后样",
                RequirementGroupRole.Preparation,
                JsonSerializer.Serialize(modeActivation, CoreRuleSetJson.Options),
                new[] { "PreWashProcedure" });
            item.AddRequirement("Washed", "WashCycles", isRequired: true, missingPolicy: RequirementMissingPolicy.RequireInput);
            await testItems.AddAsync(item);

            var main = Standard.Create(
                StandardId.Create("MAIN"),
                "Main method",
                ruleSetRef: "Standard:MAIN@1.0.0",
                status: ScopeStatus.Active);
            main.SetContribution("PillingGrade", isDefaultProducer: true, priority: 10);
            await standards.AddAsync(main);

            var isoWash = Standard.Create(
                StandardId.Create("ISO-6330"),
                "ISO 6330 Washing",
                ruleSetRef: "Standard:ISO-6330@1.0.0",
                status: ScopeStatus.Active,
                providedCapabilities: new[] { "PreWashProcedure" });
            isoWash.SetContribution(
                "WashCycles",
                isDefaultProducer: true,
                priority: 10,
                requiredInputs: new[] { "WashTemperature" });
            await standards.AddAsync(isoWash);

            if (addSecondCapabilityProvider)
            {
                var aatcc = Standard.Create(
                    StandardId.Create("AATCC-135"),
                    "AATCC 135 Washing",
                    ruleSetRef: "Standard:AATCC-135@1.0.0",
                    status: ScopeStatus.Active,
                    providedCapabilities: new[] { "PreWashProcedure" });
                aatcc.SetContribution("WashCycles", isDefaultProducer: true, priority: 20);
                await standards.AddAsync(aatcc);
            }

            var buyer = Buyer.Create(BuyerId.Create("BUYER-1"), "Runtime Contract Buyer", status: ScopeStatus.Active);
            buyer.AddPackage(BuyerPackageId.Create("PKG-1"), "Woven Package", "PKG-1", "1.0", ScopeStatus.Active);
            buyer.AddPackageLine(
                BuyerPackageId.Create("PKG-1"),
                BuyerPackageLineId.Create("L-1"),
                testItemId: TestItemId.Create("RT-ITEM"),
                priority: 10);
            if (addSecondPackage)
            {
                buyer.AddPackage(BuyerPackageId.Create("PKG-2"), "Knit Package", "PKG-2", "1.0", ScopeStatus.Active);
                buyer.AddPackageLine(
                    BuyerPackageId.Create("PKG-2"),
                    BuyerPackageLineId.Create("L-1"),
                    testItemId: TestItemId.Create("RT-ITEM"),
                    priority: 10);
            }

            await buyers.AddAsync(buyer);

            var controlSnapshot = Snapshot("1.0.0", new RuleDefinition
            {
                RuleId = "R-MODE",
                Priority = 10,
                Condition = new AndNode(new ConditionNode[]
                {
                    new ComparisonNode(new FieldExpression("BuyerCode"), ComparisonOperator.Equal, new LiteralExpression("BUYER-1")),
                    new ComparisonNode(new FieldExpression("WashRequired"), ComparisonOperator.Equal, new LiteralExpression(true))
                }),
                Actions = new[]
                {
                    new AssignAction
                    {
                        TargetParameter = "Mode",
                        Value = new LiteralExpression("Washed-Sample Mode")
                    }
                }
            });
            var controlPublication = await AddPublicationAsync(
                context,
                publications,
                clock,
                RuleSetScopeType.TestItem,
                "RT-ITEM",
                "1.0.0",
                controlSnapshot);
            var controlPolicy = RequirementPolicy.Create(
                "RuntimeModePolicy",
                RuleSetScopeType.TestItem,
                "RT-ITEM",
                controlPublication.Id,
                isEnabled: true);
            controlPolicy.ChangeStatus(ScopeStatus.Active);
            await requirementPolicies.AddAsync(controlPolicy);

            var mainSnapshot = Snapshot("1.0.0", new RuleDefinition
            {
                RuleId = "R-MAIN",
                Priority = 10,
                Condition = new AndNode(new ConditionNode[]
                {
                    new ComparisonNode(new FieldExpression("BuyerCode"), ComparisonOperator.Equal, new LiteralExpression("BUYER-1")),
                    new ExistsNode(new FieldExpression("FiberContent"))
                }),
                Actions = new[]
                {
                    new AssignAction
                    {
                        TargetParameter = "PillingGrade",
                        Value = new LiteralExpression("Washed4")
                    }
                }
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
                Actions = new[]
                {
                    new AssignAction
                    {
                        TargetParameter = "WashCycles",
                        Value = new LiteralExpression(5)
                    }
                }
            });
            await AddPublicationAsync(
                context,
                publications,
                clock,
                RuleSetScopeType.Standard,
                "ISO-6330",
                "1.0.0",
                washSnapshot);

            if (addSecondCapabilityProvider)
            {
                var aatccSnapshot = Snapshot("1.0.0", new RuleDefinition
                {
                    RuleId = "R-AATCC",
                    Priority = 10,
                    Condition = new ExistsNode(new FieldExpression("BuyerCode")),
                    Actions = new[]
                    {
                        new AssignAction
                        {
                            TargetParameter = "WashCycles",
                            Value = new LiteralExpression(9)
                        }
                    }
                });
                await AddPublicationAsync(
                    context,
                    publications,
                    clock,
                    RuleSetScopeType.Standard,
                    "AATCC-135",
                    "1.0.0",
                    aatccSnapshot);
            }

            await context.SaveChangesAsync();

            var evaluator = new ConditionEvaluator();
            var ruleSetProvider = new ScopedRuleSetProvider(publications);
            var runtime = new ParamEngineRuntime(ruleSetProvider, evaluator);
            var packageResolver = new PackageSelectionResolver(buyers, standards);
            var applicabilityResolver = new ApplicabilityResolver(applicabilityPolicies, standards, evaluator);
            var capabilityCatalog = new CapabilityProviderCatalog(context);
            var planResolver = new EvaluationPlanResolver(
                testItems,
                standards,
                families,
                buyers,
                bindings,
                requirementPolicies,
                publications,
                capabilityCatalog,
                evaluator);
            var orchestrator = new EvaluationOrchestrator(
                packageResolver,
                applicabilityResolver,
                planResolver,
                runtime,
                paramDefinitions,
                clock);
            var inputContracts = new EvaluationInputContractService(
                testItems,
                standards,
                families,
                buyers,
                bindings,
                publications,
                requirementPolicies,
                applicabilityPolicies,
                paramDefinitions,
                capabilityCatalog);
            var runtimeService = new RuntimeInputContractService(
                testItems,
                standards,
                families,
                buyers,
                inputContracts,
                packageResolver,
                applicabilityResolver,
                planResolver,
                orchestrator,
                runtime,
                evaluator,
                capabilityCatalog);

            return new TestEnvironment(context, runtimeService);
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
