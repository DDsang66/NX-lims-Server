using Microsoft.EntityFrameworkCore;
using OdmNx.Host.Application.Contracts;
using OdmNx.Host.Application.Interfaces;
using OdmNx.Host.Application.Orchestration;
using OdmNx.Host.Application.Services;
using OdmNx.Host.Authoring.Compilers;
using OdmNx.Host.Authoring.Preview;
using OdmNx.Host.Domain.Aggregates.Bindings;
using OdmNx.Host.Domain.Aggregates.Buyers;
using OdmNx.Host.Domain.Aggregates.ParamDefinitions;
using OdmNx.Host.Domain.Aggregates.Publications;
using OdmNx.Host.Domain.Aggregates.TestItems;
using OdmNx.Host.Domain.Enums;
using OdmNx.Host.Domain.ValueObjects;
using OdmNx.Host.Infrastructure.Persistence;
using OdmNx.Host.Infrastructure.Providers;
using OdmNx.Host.Infrastructure.Repositories;
using OdmNx.ParamEngine.Application.Evaluation;
using OdmNx.ParamEngine.Core.Expressions;
using Xunit;

namespace OdmNx.Host.Infrastructure.Tests;

/// <summary>
/// 实际业务例子：BuyerCode SFL_NGB_10001 下按套餐/纤维成分决定 PillingCycle，
/// Mode 默认 Original-Sample Mode。验证 DSL/AST + PackageSelection + Manual 上下文 + Host/Core 全链路。
/// </summary>
public sealed class PillingCycleFixtureTests
{
    [Fact]
    public async Task PillingCycleDsl_RunsThroughHostWithPackageAndFiberExpressions()
    {
        var databaseName = Guid.NewGuid().ToString("N");
        var options = new DbContextOptionsBuilder<HostDbContext>()
            .UseInMemoryDatabase(databaseName)
            .Options;
        var clock = new MutableClock(new DateTime(2026, 12, 24, 22, 0, 0, DateTimeKind.Utc));
        using var context = new HostDbContext(options, clock);

        var testItems = new TestItemRepository(context);
        var standards = new StandardRepository(context);
        var families = new StandardFamilyRepository(context);
        var buyers = new BuyerRepository(context);
        var publications = new RuleSetPublicationRepository(context);
        var documents = new RuleSetAuthoringDocumentRepository(context);
        var bindings = new TestItemStandardBindingRepository(context);
        var requirementPolicies = new RequirementPolicyRepository(context);
        var applicabilityPolicies = new ApplicabilityPolicyRepository(context);
        var paramDefinitions = new ParamDefinitionRepository(context);
        var unitOfWork = new HostUnitOfWork(context);

        var compiler = new RuleAuthoringCompiler();
        var authoringService = new RuleAuthoringApplicationService(
            publications,
            documents,
            compiler,
            new RuleAuthoringPreviewRunner(compiler),
            paramDefinitions,
            unitOfWork);
        var publicationService = new RuleSetPublicationService(publications, clock, unitOfWork);

        var testItem = TestItem.Create(
            TestItemId.Create("DIM_001"),
            "Pilling",
            "起球",
            null,
            TestGroup.Physics,
            status: TestItemStatus.Active);
        testItem.AddRequirementGroup("Base");
        testItem.AddRequirement("Base", "PillingCycle", true, RequirementMissingPolicy.RequireInput);
        testItem.AddRequirement("Base", "Mode", true, RequirementMissingPolicy.UseDefault, defaultValue: "Original-Sample Mode");
        await testItems.AddAsync(testItem);

        var pillingCycleDefinition = ParamDefinition.Create(
            ParamDefinitionId.Create("PillingCycle"),
            ParamValueType.Number,
            unit: "revs");
        pillingCycleDefinition.Activate();
        await paramDefinitions.AddAsync(pillingCycleDefinition);
        var modeDefinition = ParamDefinition.Create(ParamDefinitionId.Create("Mode"), ParamValueType.String);
        modeDefinition.Activate();
        await paramDefinitions.AddAsync(modeDefinition);

        var buyer = Buyer.Create(BuyerId.Create("SFL_NGB_10001"), "SFL Buyer", status: ScopeStatus.Active);
        buyer.AddPackage(BuyerPackageId.Create("PKG-WOVEN"), "Woven Package", "W", "1.0", ScopeStatus.Active);
        buyer.AddPackageLine(
            BuyerPackageId.Create("PKG-WOVEN"),
            BuyerPackageLineId.Create("L-W"),
            testItemId: TestItemId.Create("DIM_001"),
            priority: 10);
        buyer.AddPackage(BuyerPackageId.Create("PKG-KNIT"), "Knit Package", "K", "1.0", ScopeStatus.Active);
        buyer.AddPackageLine(
            BuyerPackageId.Create("PKG-KNIT"),
            BuyerPackageLineId.Create("L-K"),
            testItemId: TestItemId.Create("DIM_001"),
            priority: 10);
        buyer.AddManualPolicy(
            "PillingCyclePolicy",
            BuyerManualPolicyType.OverrideRuleSet,
            "Buyer:SFL_NGB_10001@1.0.0",
            targetScope: "DIM_001",
            targetParameters: new[] { "PillingCycle" },
            isEnabled: true);
        await buyers.AddAsync(buyer);
        await context.SaveChangesAsync();

        var dsl = await File.ReadAllTextAsync(
            Path.Combine(AppContext.BaseDirectory, "Fixtures", "standard-logic", "pilling-cycle-sfl-ngb-10001-category.v1.dsl"));
        var draft = await authoringService.CreateDraftAsync(new CreateRuleAuthoringDraftCommand(
            RuleSetScopeType.Buyer,
            "SFL_NGB_10001",
            "1.0.0",
            "1.0",
            AuthoringSourceFormat.Dsl,
            dsl));
        Assert.True(draft.IsSuccess, draft.Error?.Message + " " + string.Join("; ", draft.Error?.Details ?? Array.Empty<string>()));
        await publicationService.PublishAsync(new RuleSetPublicationActionCommand(draft.Value!.Publication.Id, "fixture"));
        await publicationService.ActivateAsync(new RuleSetPublicationActionCommand(draft.Value.Publication.Id, "fixture"));

        var evaluator = new ConditionEvaluator();
        var provider = new ScopedRuleSetProvider(publications);
        var runtime = new ParamEngineRuntime(provider, evaluator);
        var orchestrator = new EvaluationOrchestrator(
            new PackageSelectionResolver(buyers, standards),
            new ApplicabilityResolver(applicabilityPolicies, standards, evaluator),
            new EvaluationPlanResolver(
                testItems,
                standards,
                families,
                buyers,
                bindings,
                requirementPolicies,
                publications,
                new CapabilityProviderCatalog(context),
                evaluator),
            runtime,
            paramDefinitions,
            clock);

        async Task<EvaluationRunResult> Run(string packageId, string packageLineId, params (string Name, string Category, int Percent)[] fibers)
        {
            var result = await orchestrator.EvaluateAsync(new EvaluationRequest
            {
                TestItemId = "DIM_001",
                BuyerId = "SFL_NGB_10001",
                PackageSelections = new[] { new PackageSelectionInput(packageId, packageLineId) },
                Inputs = new Dictionary<string, object?>
                {
                    ["BuyerCode"] = "SFL_NGB_10001",
                    ["FiberContent"] = fibers.Select(fiber => new Dictionary<string, object?>
                    {
                        ["Name"] = fiber.Name,
                        ["Category"] = fiber.Category,
                        ["Percent"] = fiber.Percent
                    }).ToArray()
                }
            });
            Assert.True(result.IsSuccess, result.Error?.Message + " " + string.Join("; ", result.Error?.Details ?? Array.Empty<string>()));
            return result.Value!;
        }

        var woven = await Run("PKG-WOVEN", "L-W", ("Polyester", "Synthetic", 100));
        Assert.Equal(2000L, Convert.ToInt64(woven.Parameters["PillingCycle"]));
        Assert.Equal("Original-Sample Mode", woven.Parameters["Mode"]);

        var plant = await Run("PKG-KNIT", "L-K", ("Cotton", "Plant", 70), ("Polyester", "Synthetic", 20), ("Ramie", "Plant", 10));
        Assert.Equal(14400L, Convert.ToInt64(plant.Parameters["PillingCycle"]));
        Assert.Equal("Original-Sample Mode", plant.Parameters["Mode"]);

        // 植物合计 60 高于动物 10 与合成 30：尽管含动物纤维，仍按“类别合计最大”走 14400。
        var plantWithAnimal = await Run("PKG-KNIT", "L-K", ("Cotton", "Plant", 60), ("Wool", "Animal", 10), ("Polyester", "Synthetic", 30));
        Assert.Equal(14400L, Convert.ToInt64(plantWithAnimal.Parameters["PillingCycle"]));
        Assert.Equal("Original-Sample Mode", plantWithAnimal.Parameters["Mode"]);

        var animal = await Run("PKG-KNIT", "L-K", ("Wool", "Animal", 60), ("Cotton", "Plant", 30), ("Polyester", "Synthetic", 10));
        Assert.Equal(7200L, Convert.ToInt64(animal.Parameters["PillingCycle"]));
        Assert.Equal("Original-Sample Mode", animal.Parameters["Mode"]);

        var synthetic = await Run("PKG-KNIT", "L-K", ("Polyester", "Synthetic", 50), ("Viscose", "ManMade", 10), ("Cotton", "Plant", 40));
        Assert.Equal(10800L, Convert.ToInt64(synthetic.Parameters["PillingCycle"]));
        Assert.Equal("Original-Sample Mode", synthetic.Parameters["Mode"]);
        Assert.Equal(ValidationStatus.Valid, synthetic.Validation.Status);
        var modeValidation = Assert.Single(synthetic.Validation.Items, item => item.ParamName == "Mode");
        Assert.Equal(RequirementValidationStatus.FilledByDefault, modeValidation.Status);
        Assert.Equal("Original-Sample Mode", modeValidation.Value);
        Assert.All(synthetic.Validation.ParameterValidations, item => Assert.Equal(ParameterValidationStatus.Valid, item.Status));
    }

    private sealed class MutableClock : IClock
    {
        public MutableClock(DateTime utcNow) => UtcNow = utcNow;
        public DateTime UtcNow { get; set; }
    }
}
