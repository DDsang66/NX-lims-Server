using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using OdmNx.Host.Application.Contracts;
using OdmNx.Host.Application.Interfaces;
using OdmNx.Host.Application.Orchestration;
using OdmNx.Host.Application.Services;
using OdmNx.Host.Authoring.Compilers;
using OdmNx.Host.Authoring.Preview;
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
using OdmNx.Host.Infrastructure.Providers;
using OdmNx.Host.Infrastructure.Repositories;
using OdmNx.ParamEngine.Application.Evaluation;
using OdmNx.ParamEngine.Core.Expressions;
using Xunit;

namespace OdmNx.Host.Infrastructure.Tests;

/// <summary>
/// 从《标准逻辑解读-v1.xlsx》抽取少量标准逻辑转换为 Core RuleSet JSON，
/// 经 Authoring 草稿 → Publication → Host EvaluationOrchestrator → Core Runtime 全链路验证。
/// 详细转换假设见 tests/fixtures/standard-logic/README.md。
/// </summary>
public sealed class StandardLogicFixtureTests
{
    [Fact]
    public async Task StandardLogicFixtures_ConvertedJson_RunThroughHostAndCore()
    {
        var databaseName = Guid.NewGuid().ToString("N");
        var options = new DbContextOptionsBuilder<HostDbContext>()
            .UseInMemoryDatabase(databaseName)
            .Options;
        var clock = new MutableClock(new DateTime(2026, 12, 24, 21, 0, 0, DateTimeKind.Utc));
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
        var previewRunner = new RuleAuthoringPreviewRunner(compiler);
        var authoringService = new RuleAuthoringApplicationService(
            publications,
            documents,
            compiler,
            previewRunner,
            paramDefinitions,
            unitOfWork);
        var publicationService = new RuleSetPublicationService(publications, clock, unitOfWork);

        await testItems.AddAsync(TestItem.Create(
            TestItemId.Create("STD_LOGIC"),
            "Standard Logic Fixture TestItem",
            "标准逻辑夹具测试项",
            null,
            TestGroup.Physics,
            status: TestItemStatus.Active));

        var evaluator = new ConditionEvaluator();
        var provider = new ScopedRuleSetProvider(publications);
        var runtime = new ParamEngineRuntime(provider, evaluator);
        var packageResolver = new PackageSelectionResolver(buyers, standards);
        var applicabilityResolver = new ApplicabilityResolver(applicabilityPolicies, standards, evaluator);
        var planResolver = new EvaluationPlanResolver(
            testItems,
            standards,
            families,
            buyers,
            bindings,
            requirementPolicies,
            publications,
            new CapabilityProviderCatalog(context),
            evaluator);
        var orchestrator = new EvaluationOrchestrator(
            packageResolver,
            applicabilityResolver,
            planResolver,
            runtime,
            paramDefinitions,
            clock);

        var cases = new[]
        {
            new FixtureCase(
                "aatcc-tm8.v1.json",
                "AATCC TM8",
                new Dictionary<string, object?> { ["StandardCode"] = "AATCC TM8" },
                new Dictionary<string, object?>
                {
                    ["RubbingFingerSize"] = "ø16mm",
                    ["RubbingLoad"] = "9N",
                    ["RubbingStroke"] = "104mm",
                    ["RubbingClothSize"] = "50mm×50mm",
                    ["RubbingTimes"] = 10L,
                    ["MoistureContent"] = "60%~70%"
                }),
            new FixtureCase(
                "iso-105-x12.v1.json",
                "ISO 105-X12",
                new Dictionary<string, object?>
                {
                    ["StandardCode"] = "ISO 105-X12",
                    ["SurfaceStates"] = "Raised"
                },
                new Dictionary<string, object?>
                {
                    ["RubbingFingerSize"] = "19mm×25.4mm",
                    ["RubbingLoad"] = "9N",
                    ["RubbingStroke"] = "104mm",
                    ["RubbingClothSize"] = "25mm×100mm",
                    ["RubbingTimes"] = 10L,
                    ["MoistureContent"] = "95%~100%"
                }),
            new FixtureCase(
                "iso-6330.v1.json",
                "ISO 6330",
                new Dictionary<string, object?>
                {
                    ["StandardCode"] = "ISO 6330",
                    ["Buyer"] = "/",
                    ["MachineType"] = "Type A",
                    ["ReferenceDetergent"] = "Reference Detergents 7",
                    ["Temperature"] = "95℃",
                    ["WashingProcess"] = "Normal",
                    ["FiberContent"] = "Cellulosic Fibres",
                    ["CellulosicFibrePercent"] = 60
                },
                new Dictionary<string, object?>
                {
                    ["MachineType"] = "Type A",
                    ["ReferenceDetergents"] = new[] { "Reference Detergents 2", "Reference Detergents 3", "Reference Detergents 6", "Reference Detergents 7" },
                    ["ReferenceDetergentsDosage"] = "47g",
                    ["WashLoad"] = "2kg",
                    ["WashingTemperature"] = "92℃",
                    ["BallastType"] = "Type I",
                    ["WashingCycle"] = 1L,
                    ["WashProcedure"] = "9N"
                }),
            new FixtureCase(
                "aatcc-tm135.v1.json",
                "AATCC TM135",
                new Dictionary<string, object?>
                {
                    ["StandardCode"] = "AATCC TM135",
                    ["Buyer"] = "/",
                    ["Temperature"] = "30℃",
                    ["WashingProcess"] = "Normal",
                    ["DryingProcedure"] = "Tumble Dry Low",
                    ["ReferenceDetergent"] = "AATCC 1993 Standard Reference Detergent"
                },
                new Dictionary<string, object?>
                {
                    ["ReferenceDetergents"] = "AATCC 1993 Standard Reference Detergent",
                    ["ReferenceDetergentsDosage"] = "66g",
                    ["WashLoad"] = "1.8kg(4.0lb)",
                    ["WashProcedure"] = "Machine Wash Cold Normal Cycle",
                    ["TestNo"] = "(1)II",
                    ["DryingNo"] = "(A)ii",
                    ["WashingTemperature"] = "27℃",
                    ["BallastType"] = "Type 1",
                    ["WashingCycle"] = 3L
                })
        };

        var seedKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var expected in cases.SelectMany(fixtureCase => fixtureCase.Expected))
        {
            if (!seedKeys.Add(expected.Key))
                continue;
            var valueType = expected.Value switch
            {
                long => ParamValueType.Number,
                string[] => ParamValueType.List,
                _ => ParamValueType.String
            };
            var definition = ParamDefinition.Create(ParamDefinitionId.Create(expected.Key), valueType);
            definition.Activate();
            await paramDefinitions.AddAsync(definition);
        }
        await context.SaveChangesAsync();

        foreach (var fixtureCase in cases)
        {
            var sourceText = await File.ReadAllTextAsync(
                Path.Combine(AppContext.BaseDirectory, "Fixtures", "standard-logic", fixtureCase.FileName));

            await standards.AddAsync(Standard.Create(
                StandardId.Create(fixtureCase.StandardId),
                $"{fixtureCase.StandardId} logic fixture",
                ruleSetRef: $"Standard:{fixtureCase.StandardId}@1.0.0",
                status: ScopeStatus.Active));
            await context.SaveChangesAsync();

            var draft = await authoringService.CreateDraftAsync(new CreateRuleAuthoringDraftCommand(
                RuleSetScopeType.Standard,
                fixtureCase.StandardId,
                "1.0.0",
                "1.0",
                AuthoringSourceFormat.CanonicalJson,
                sourceText));
            Assert.True(draft.IsSuccess, $"{fixtureCase.FileName}: {draft.Error?.Message} {string.Join("; ", draft.Error?.Details ?? Array.Empty<string>())}");

            var publish = await publicationService.PublishAsync(
                new RuleSetPublicationActionCommand(draft.Value!.Publication.Id, "fixture-test"));
            Assert.True(publish.IsSuccess, publish.Error?.Message);
            var activate = await publicationService.ActivateAsync(
                new RuleSetPublicationActionCommand(draft.Value.Publication.Id, "fixture-test"));
            Assert.True(activate.IsSuccess, activate.Error?.Message);

            var result = await orchestrator.EvaluateAsync(new EvaluationRequest
            {
                TestItemId = "STD_LOGIC",
                StandardIds = new[] { fixtureCase.StandardId },
                Inputs = fixtureCase.Inputs,
                ExternalReference = fixtureCase.FileName
            });

            Assert.True(result.IsSuccess, $"{fixtureCase.FileName}: {result.Error?.Message} {string.Join("; ", result.Error?.Details ?? Array.Empty<string>())}");
            var run = result.Value!;
            Assert.Equal(EvaluationOutcome.Completed, run.Outcome);

            foreach (var expected in fixtureCase.Expected)
            {
                Assert.True(
                    run.Parameters.TryGetValue(expected.Key, out var actual),
                    $"{fixtureCase.FileName}: missing output '{expected.Key}'");
                AssertValueEquals(fixtureCase.FileName, expected.Key, expected.Value, actual);
            }
        }

        // ISO 6330 第二组：Type B 买家分支、洗涤温度换算、球类型 III、买家洗涤次数输入
        var typeB = await orchestrator.EvaluateAsync(new EvaluationRequest
        {
            TestItemId = "STD_LOGIC",
            StandardIds = new[] { "ISO 6330" },
            Inputs = new Dictionary<string, object?>
            {
                ["StandardCode"] = "ISO 6330",
                ["Buyer"] = "Gloria Jeans",
                ["MachineType"] = "Type B",
                ["ReferenceDetergent"] = "Reference Detergents 1",
                ["Temperature"] = "30℃",
                ["WashingProcess"] = "Normal",
                ["FiberContent"] = "Other Fibres",
                ["BuyerWashingCycle"] = 12
            },
            ExternalReference = "iso-6330-type-b"
        });
        Assert.True(typeB.IsSuccess, typeB.Error?.Message);
        var typeBRun = typeB.Value!;
        Assert.Equal("Type B", typeBRun.Parameters["MachineType"]);
        Assert.Equal("66g", typeBRun.Parameters["ReferenceDetergentsDosage"]);
        Assert.Equal("27℃", typeBRun.Parameters["WashingTemperature"]);
        Assert.Equal("Type III", typeBRun.Parameters["BallastType"]);
        Assert.Equal("Machine Wash Cold Normal Cycle", typeBRun.Parameters["WashProcedure"]);
        Assert.Equal(12L, Convert.ToInt64(typeBRun.Parameters["WashingCycle"]));
        var detergents = Assert.IsAssignableFrom<IEnumerable<object?>>(
            typeBRun.Parameters["ReferenceDetergents"]);
        Assert.Equal(
            new[] { "Reference Detergents 1", "Reference Detergents 2", "Reference Detergents 3" },
            detergents.Select(value => value?.ToString() ?? string.Empty).ToArray());

        // AATCC TM135 第二组：60℃ + Gentle + Line Dry + 买家洗涤次数输入
        var tm135Second = await orchestrator.EvaluateAsync(new EvaluationRequest
        {
            TestItemId = "STD_LOGIC",
            StandardIds = new[] { "AATCC TM135" },
            Inputs = new Dictionary<string, object?>
            {
                ["StandardCode"] = "AATCC TM135",
                ["Buyer"] = "BuyerX",
                ["BuyerWashingCycle"] = 7,
                ["Temperature"] = "60℃",
                ["WashingProcess"] = "Gentle",
                ["DryingProcedure"] = "Line Dry",
                ["ReferenceDetergent"] = "AATCC 1993 Standard Reference Detergent"
            },
            ExternalReference = "aatcc-tm135-gentle-60"
        });
        Assert.True(tm135Second.IsSuccess, tm135Second.Error?.Message);
        var tm135Run = tm135Second.Value!;
        Assert.Equal("Machine Wash Very Hot Gentle Cycle", tm135Run.Parameters["WashProcedure"]);
        Assert.Equal("(2)V", tm135Run.Parameters["TestNo"]);
        Assert.Equal("(B)", tm135Run.Parameters["DryingNo"]);
        Assert.Equal("60℃", tm135Run.Parameters["WashingTemperature"]);
        Assert.Equal(7L, Convert.ToInt64(tm135Run.Parameters["WashingCycle"]));
    }

    private static void AssertValueEquals(string fixture, string key, object? expected, object? actual)
    {
        if (expected is string[] expectedArray)
        {
            Assert.True(actual is IEnumerable<object?>, $"{fixture}: '{key}' expected a collection but got {actual?.GetType().Name ?? "null"}");
            Assert.Equal(
                expectedArray,
                ((IEnumerable<object?>)actual!).Select(value => value?.ToString()).ToArray());
            return;
        }

        if (expected is long expectedLong)
        {
            Assert.Equal(expectedLong, Convert.ToInt64(actual));
            return;
        }

        Assert.Equal(expected?.ToString(), actual?.ToString());
    }

    private sealed record FixtureCase(
        string FileName,
        string StandardId,
        IReadOnlyDictionary<string, object?> Inputs,
        IReadOnlyDictionary<string, object?> Expected);

    private sealed class MutableClock : IClock
    {
        public MutableClock(DateTime utcNow) => UtcNow = utcNow;
        public DateTime UtcNow { get; set; }
    }
}
