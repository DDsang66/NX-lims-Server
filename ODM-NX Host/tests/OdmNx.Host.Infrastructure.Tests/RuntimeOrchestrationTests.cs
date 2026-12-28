using Microsoft.EntityFrameworkCore;
using OdmNx.Host.Application.Contracts;
using OdmNx.Host.Application.Interfaces;
using OdmNx.Host.Application.Orchestration;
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
using OdmNx.ParamEngine.Core.Evaluation;
using OdmNx.ParamEngine.Core.Expressions;
using Xunit;

namespace OdmNx.Host.Infrastructure.Tests;

public sealed class RuntimeOrchestrationTests
{
    /// <summary>
    /// 端到端验证中性编排：控制策略输出 → 需求组激活 → 套餐/绑定/标准/买家覆盖层 →
    /// 参数依赖拓扑顺序 → Core 执行与来源汇总，且输入中不出现 CheckListItem。
    /// </summary>
    [Fact]
    public async Task Orchestrator_ExecutesNeutralPlanWithControlPackageAndDependencies()
    {
        var databaseName = Guid.NewGuid().ToString("N");
        var options = new DbContextOptionsBuilder<HostDbContext>()
            .UseInMemoryDatabase(databaseName)
            .Options;
        var clock = new MutableClock(new DateTime(2026, 12, 24, 10, 0, 0, DateTimeKind.Utc));
        using var context = new HostDbContext(options, clock);

        var testItems = new TestItemRepository(context);
        var standards = new StandardRepository(context);
        var families = new StandardFamilyRepository(context);
        var buyers = new BuyerRepository(context);
        var publications = new RuleSetPublicationRepository(context);
        var bindings = new TestItemStandardBindingRepository(context);
        var requirementPolicies = new RequirementPolicyRepository(context);
        var applicabilityPolicies = new ApplicabilityPolicyRepository(context);

        var testItem = TestItem.Create(
            TestItemId.Create("DIM_001"),
            "Dimensional Stability",
            "尺寸稳定性",
            null,
            TestGroup.Physics,
            status: TestItemStatus.Active);
        testItem.AddRequirementGroup("Base");
        testItem.AddRequirement("Base", "PillingGrade");
        testItem.AddRequirementGroup(
            "PreWash",
            "预洗",
            RequirementGroupRole.Preparation,
            Comparison("RequirementMode", "Equal", "\"Washed\""));
        testItem.AddRequirement("PreWash", "WashCycles");
        await testItems.AddAsync(testItem);

        var washStandard = Standard.Create(
            StandardId.Create("ISO-6330"),
            "Washing procedure",
            ruleSetRef: "Standard:ISO-6330@1.0.0",
            status: ScopeStatus.Active);
        washStandard.SetContribution("WashCycles", isDefaultProducer: true, priority: 10);

        var pillingStandard = Standard.Create(
            StandardId.Create("ISO-12945-2"),
            "Pilling",
            ruleSetRef: "Standard:ISO-12945-2@1.0.0",
            status: ScopeStatus.Active);
        pillingStandard.SetContribution(
            "PillingGrade",
            isDefaultProducer: true,
            priority: 10,
            requiredInputs: new[] { "WashCycles" });
        await standards.AddAsync(washStandard);
        await standards.AddAsync(pillingStandard);

        var buyer = Buyer.Create(BuyerId.Create("MANGO"), "Mango Buyer", status: ScopeStatus.Active);
        buyer.AddPackage(BuyerPackageId.Create("PKG-A"), "A套餐", "A", "1.0", ScopeStatus.Active);
        buyer.AddPackageLine(
            BuyerPackageId.Create("PKG-A"),
            BuyerPackageLineId.Create("L-1"),
            testItemId: TestItemId.Create("DIM_001"),
            ruleSetRef: "BuyerPackageItem:PKG-A:L-1@1.0.0",
            priority: 10);
        buyer.AddPackage(BuyerPackageId.Create("PKG-B"), "B套餐", "B", "1.0", ScopeStatus.Active);
        buyer.AddPackageLine(
            BuyerPackageId.Create("PKG-B"),
            BuyerPackageLineId.Create("L-1"),
            testItemId: TestItemId.Create("DIM_001"),
            ruleSetRef: "BuyerPackageItem:PKG-B:L-1@1.0.0",
            priority: 5);
        buyer.AddManualPolicy(
            "BuyerWashOverride",
            BuyerManualPolicyType.OverrideRuleSet,
            "Buyer:MANGO@1.0.0",
            targetScope: "DIM_001",
            targetParameters: new[] { "BuyerWashNote" },
            isEnabled: true);
        await buyers.AddAsync(buyer);

        var binding = TestItemStandardBinding.Create(
            TestItemId.Create("DIM_001"),
            StandardId.Create("ISO-12945-2"),
            null,
            "TestItemStandardBinding:DIM_001:ISO-12945-2@1.0.0",
            null,
            10,
            ScopeStatus.Active,
            null);
        binding.SetRequirement("BindingExtra", false, RequirementMissingPolicy.RequireInput);
        await bindings.AddAsync(binding);

        var controlPublication = await AddPublicationAsync(
            context,
            publications,
            clock,
            RuleSetScopeType.TestItem,
            "DIM_001",
            "1.0.0",
            RuleSetJson(
                "1.0.0",
                Rule(
                    "R-CONTROL",
                    10,
                    Comparison("NeedWash", "Equal", "true"),
                    ("RequirementMode", "\"Washed\""))));
        await AddPublicationAsync(
            context,
            publications,
            clock,
            RuleSetScopeType.BuyerPackageItem,
            "PKG-A:L-1",
            "1.0.0",
            RuleSetJson(
                "1.0.0",
                Rule(
                    "R-PACKAGE",
                    10,
                    Comparison("Manual.SelectedPackage.PackageId", "Equal", "\"PKG-A\""),
                    ("SelectedPackageTag", "\"A\""))));
        await AddPublicationAsync(
            context,
            publications,
            clock,
            RuleSetScopeType.Standard,
            "ISO-6330",
            "1.0.0",
            RuleSetJson(
                "1.0.0",
                Rule(
                    "R-WASH",
                    10,
                    Comparison("NeedWash", "Equal", "true"),
                    ("WashCycles", "5"))));
        await AddPublicationAsync(
            context,
            publications,
            clock,
            RuleSetScopeType.TestItemStandardBinding,
            "DIM_001:ISO-12945-2",
            "1.0.0",
            RuleSetJson(
                "1.0.0",
                Rule(
                    "R-BINDING",
                    10,
                    Comparison("NeedWash", "Equal", "true"),
                    ("BindingNote", "\"bound\""))));
        await AddPublicationAsync(
            context,
            publications,
            clock,
            RuleSetScopeType.Buyer,
            "MANGO",
            "1.0.0",
            RuleSetJson(
                "1.0.0",
                Rule(
                    "R-BUYER",
                    10,
                    Comparison("NeedWash", "Equal", "true"),
                    ("BuyerWashNote", "\"confirmed\""))));
        await AddPublicationAsync(
            context,
            publications,
            clock,
            RuleSetScopeType.Standard,
            "ISO-12945-2",
            "1.0.0",
            RuleSetJson(
                "1.0.0",
                Rule(
                    "R-PILLING",
                    10,
                    Comparison("WashCycles", "GreaterThanOrEqual", "5"),
                    ("PillingGrade", "\"Washed4\""))));

        var requirementPolicy = RequirementPolicy.Create(
            "PreWashControl",
            RuleSetScopeType.TestItem,
            "DIM_001",
            controlPublication.Id,
            isEnabled: true);
        requirementPolicy.ChangeStatus(ScopeStatus.Active);
        await requirementPolicies.AddAsync(requirementPolicy);

        var applicabilityPolicy = ApplicabilityPolicy.Create(
            "KnittedExclusion",
            RuleSetScopeType.Standard,
            "ISO-12945-2",
            ApplicabilityTargetType.Standard,
            null,
            Comparison("FabricStructure", "Equal", "\"Knitted\""),
            ApplicabilityOutcome.NotApplicable,
            "STANDARD_SCOPE_EXCLUDED",
            "Knitted structure excluded.",
            "1.0");
        applicabilityPolicy.ChangeStatus(ScopeStatus.Active);
        await applicabilityPolicies.AddAsync(applicabilityPolicy);
        await context.SaveChangesAsync();

        var orchestrator = CreateOrchestrator(
            testItems,
            standards,
            families,
            buyers,
            publications,
            bindings,
            requirementPolicies,
            applicabilityPolicies,
            new ParamDefinitionRepository(context),
            context,
            clock);

        var request = new EvaluationRequest
        {
            TestItemId = "DIM_001",
            StandardIds = new[] { "ISO-6330", "ISO-12945-2" },
            BuyerId = "MANGO",
            PackageSelections = new[] { new PackageSelectionInput("PKG-A", "L-1") },
            Inputs = new Dictionary<string, object?>
            {
                ["NeedWash"] = true,
                ["FabricStructure"] = "Woven"
            },
            ExternalReference = "ORDER-123"
        };
        var result = await orchestrator.EvaluateAsync(request);

        Assert.True(result.IsSuccess, result.Error?.Message);
        var run = result.Value!;
        Assert.Equal(EvaluationOutcome.Completed, run.Outcome);
        Assert.Equal("ORDER-123", run.ExternalReference);
        Assert.Equal("DIM_001", run.TestItemId);
        Assert.Equal("MANGO", run.BuyerId);
        var selected = Assert.Single(run.PackageSelections);
        Assert.Equal("PKG-A", selected.PackageId);
        Assert.Equal("L-1", selected.PackageLineId);
        Assert.Equal("Explicit", selected.SelectedBy);

        Assert.NotNull(run.Plan);
        var layers = run.Plan!.Layers;
        Assert.Equal(6, layers.Count);
        Assert.True(layers[0].IsControlLayer);
        Assert.Equal("RequirementPolicy:TestItem:DIM_001:PreWashControl", layers[0].LayerKey);

        var washLayer = layers.Single(layer => layer.LayerKey == "Standard:ISO-6330");
        var pillingLayer = layers.Single(layer => layer.LayerKey == "Standard:ISO-12945-2");
        Assert.True(washLayer.Order < pillingLayer.Order);
        Assert.Contains("Standard:ISO-6330", pillingLayer.Dependencies);
        Assert.Contains(layers, layer => layer.LayerKey == "BuyerPackageItem:PKG-A:L-1");
        Assert.Contains(layers, layer => layer.LayerKey == "TestItemStandardBinding:DIM_001:ISO-12945-2");
        Assert.Contains(layers, layer => layer.LayerKey == "BuyerManual:MANGO:BuyerWashOverride");

        Assert.Contains(run.Plan.Requirements, requirement => requirement.GroupKey == "Base" && requirement.ParamName == "PillingGrade");
        Assert.Contains(run.Plan.Requirements, requirement => requirement.GroupKey == "PreWash" && requirement.ParamName == "WashCycles");
        Assert.Contains(run.Plan.Requirements, requirement => requirement.ParamName == "BindingExtra");

        Assert.Equal("Washed", run.Parameters["RequirementMode"]);
        Assert.Equal("A", run.Parameters["SelectedPackageTag"]);
        Assert.Equal(5L, run.Parameters["WashCycles"]);
        Assert.Equal("bound", run.Parameters["BindingNote"]);
        Assert.Equal("confirmed", run.Parameters["BuyerWashNote"]);
        Assert.Equal("Washed4", run.Parameters["PillingGrade"]);

        Assert.Contains(
            run.ParameterResolutions,
            resolution => resolution.ParamName == "PillingGrade" &&
                          resolution.SourceLayerKey == "Standard:ISO-12945-2");
        Assert.Contains(
            run.ParameterResolutions,
            resolution => resolution.ParamName == "WashCycles" &&
                          resolution.SourceLayerKey == "Standard:ISO-6330");
        Assert.Equal(6, run.LayerExecutions.Count);
        Assert.Contains(
            run.LayerExecutions,
            execution => execution.LayerKey == "Standard:ISO-12945-2" &&
                         execution.RuleTraces.Count == 1 &&
                         execution.RuleTraces[0].Matched);

        var preview = await orchestrator.PreviewPlanAsync(request);
        Assert.True(preview.IsSuccess, preview.Error?.Message);
        var planPreview = preview.Value!;
        Assert.Equal(EvaluationOutcome.Completed, planPreview.Outcome);
        Assert.Equal(6, planPreview.Plan.Layers.Count);
        Assert.Equal("Washed", planPreview.ControlOutputs["RequirementMode"]);
        Assert.Contains(planPreview.Plan.Requirements, requirement => requirement.GroupKey == "PreWash");
        Assert.DoesNotContain("PillingGrade", planPreview.ControlOutputs.Keys);
        Assert.Single(planPreview.PackageSelections);
    }

    /// <summary>验证标准适用性 N/A、授权强制适用覆盖链与未授权指令忽略。</summary>
    [Fact]
    public async Task Orchestrator_HandlesNotApplicableAndAuthorizedOverride()
    {
        var databaseName = Guid.NewGuid().ToString("N");
        var options = new DbContextOptionsBuilder<HostDbContext>()
            .UseInMemoryDatabase(databaseName)
            .Options;
        var clock = new MutableClock(new DateTime(2026, 12, 24, 11, 0, 0, DateTimeKind.Utc));
        using var context = new HostDbContext(options, clock);

        var testItems = new TestItemRepository(context);
        var standards = new StandardRepository(context);
        var families = new StandardFamilyRepository(context);
        var buyers = new BuyerRepository(context);
        var publications = new RuleSetPublicationRepository(context);
        var bindings = new TestItemStandardBindingRepository(context);
        var requirementPolicies = new RequirementPolicyRepository(context);
        var applicabilityPolicies = new ApplicabilityPolicyRepository(context);

        var testItem = TestItem.Create(
            TestItemId.Create("DIM_002"),
            "Seam Slippage",
            "接缝滑移",
            null,
            TestGroup.Physics,
            status: TestItemStatus.Active);
        testItem.AddRequirementGroup("Base");
        testItem.AddRequirement("Base", "SeamResult");
        await testItems.AddAsync(testItem);

        var standard = Standard.Create(
            StandardId.Create("ISO-13936-1"),
            "Seam slippage",
            ruleSetRef: "Standard:ISO-13936-1@1.0.0",
            status: ScopeStatus.Active);
        await standards.AddAsync(standard);

        await AddPublicationAsync(
            context,
            publications,
            clock,
            RuleSetScopeType.Standard,
            "ISO-13936-1",
            "1.0.0",
            RuleSetJson(
                "1.0.0",
                Rule(
                    "R-SEAM",
                    10,
                    Comparison("FabricStructure", "Equal", "\"Knitted\""),
                    ("SeamResult", "\"Done\""))));

        var policy = ApplicabilityPolicy.Create(
            "KnittedExclusion",
            RuleSetScopeType.Standard,
            "ISO-13936-1",
            ApplicabilityTargetType.Standard,
            null,
            Comparison("FabricStructure", "Equal", "\"Knitted\""),
            ApplicabilityOutcome.NotApplicable,
            "STANDARD_SCOPE_EXCLUDED",
            "Knitted structure excluded.",
            "1.0");
        policy.ChangeStatus(ScopeStatus.Active);
        await applicabilityPolicies.AddAsync(policy);
        await context.SaveChangesAsync();

        var orchestrator = CreateOrchestrator(
            testItems,
            standards,
            families,
            buyers,
            publications,
            bindings,
            requirementPolicies,
            applicabilityPolicies,
            new ParamDefinitionRepository(context),
            context,
            clock);

        var request = new EvaluationRequest
        {
            TestItemId = "DIM_002",
            StandardIds = new[] { "ISO-13936-1" },
            Inputs = new Dictionary<string, object?> { ["FabricStructure"] = "Knitted" }
        };

        var notApplicable = await orchestrator.EvaluateAsync(request);
        Assert.True(notApplicable.IsSuccess, notApplicable.Error?.Message);
        Assert.Equal(EvaluationOutcome.NotApplicable, notApplicable.Value!.Outcome);
        Assert.Null(notApplicable.Value.Plan);
        Assert.Empty(notApplicable.Value.Parameters);
        Assert.Empty(notApplicable.Value.LayerExecutions);
        var notApplicableDecision = Assert.Single(
            notApplicable.Value.ApplicabilityDecisions,
            decision => decision.TargetType == ApplicabilityTargetType.Standard);
        Assert.Equal(ApplicabilityDecisionOutcome.NotApplicable, notApplicableDecision.Outcome);
        Assert.Equal("STANDARD_SCOPE_EXCLUDED", notApplicableDecision.ReasonCode);

        var forcedRequest = request with
        {
            ApplicabilityOverrides = new[]
            {
                new ApplicabilityOverrideDirective(
                    ApplicabilityTargetType.Standard,
                    "ISO-13936-1",
                    ForceApplicable: true,
                    ReasonCode: "ORDER_FORCE_TEST",
                    ReasonText: "Customer requested mandatory test.",
                    AuthorizationReference: "AUTH-1",
                    IsAuthorized: true)
            }
        };
        var forced = await orchestrator.EvaluateAsync(forcedRequest);
        Assert.True(forced.IsSuccess, forced.Error?.Message);
        Assert.Equal(EvaluationOutcome.ForcedCompleted, forced.Value!.Outcome);
        Assert.NotNull(forced.Value.Plan);
        Assert.Equal("Done", forced.Value.Parameters["SeamResult"]);
        var forcedDecision = Assert.Single(
            forced.Value.ApplicabilityDecisions,
            decision => decision.TargetType == ApplicabilityTargetType.Standard);
        Assert.Equal(ApplicabilityDecisionOutcome.ForcedApplicable, forcedDecision.Outcome);
        Assert.NotNull(forcedDecision.OverriddenDecision);
        Assert.Equal(ApplicabilityDecisionOutcome.NotApplicable, forcedDecision.OverriddenDecision!.Outcome);
        Assert.Equal("STANDARD_SCOPE_EXCLUDED", forcedDecision.OverriddenDecision.ReasonCode);
        Assert.Equal("ORDER_FORCE_TEST", forcedDecision.OverrideReasonCode);
        Assert.Equal("AUTH-1", forcedDecision.AuthorizationReference);

        var unauthorizedRequest = request with
        {
            ApplicabilityOverrides = new[]
            {
                new ApplicabilityOverrideDirective(
                    ApplicabilityTargetType.Standard,
                    "ISO-13936-1",
                    ForceApplicable: true,
                    ReasonCode: "ORDER_FORCE_TEST",
                    IsAuthorized: false)
            }
        };
        var unauthorized = await orchestrator.EvaluateAsync(unauthorizedRequest);
        Assert.True(unauthorized.IsSuccess, unauthorized.Error?.Message);
        Assert.Equal(EvaluationOutcome.NotApplicable, unauthorized.Value!.Outcome);
        Assert.Contains(
            unauthorized.Value.Diagnostics,
            diagnostic => diagnostic.Code == HostRuntimeDiagnosticCodes.ApplicabilityOverrideUnauthorized);
    }

    /// <summary>验证套餐选择策略：默认冲突暴露、显式选择、优先级、等价去重与显式选择要求。</summary>
    [Fact]
    public async Task PackageSelectionResolver_AppliesBuyerPolicies()
    {
        var databaseName = Guid.NewGuid().ToString("N");
        var options = new DbContextOptionsBuilder<HostDbContext>()
            .UseInMemoryDatabase(databaseName)
            .Options;
        var clock = new MutableClock(new DateTime(2026, 12, 24, 12, 0, 0, DateTimeKind.Utc));
        using var context = new HostDbContext(options, clock);

        var buyers = new BuyerRepository(context);
        var standards = new StandardRepository(context);

        var conflictBuyer = Buyer.Create(BuyerId.Create("B-CONFLICT"), "Conflict Buyer");
        AddPackage(conflictBuyer, "P1", "L1", "R1", 10);
        AddPackage(conflictBuyer, "P2", "L2", "R2", 5);
        await buyers.AddAsync(conflictBuyer);

        var priorityBuyer = Buyer.Create(
            BuyerId.Create("B-PRIORITY"),
            "Priority Buyer",
            defaultPackageSelectionPolicy: PackageSelectionPolicyMode.Priority);
        AddPackage(priorityBuyer, "P1", "L1", "R1", 10);
        AddPackage(priorityBuyer, "P2", "L2", "R2", 5);
        await buyers.AddAsync(priorityBuyer);

        var equivalentBuyer = Buyer.Create(
            BuyerId.Create("B-EQUIV"),
            "Equivalent Buyer",
            defaultPackageSelectionPolicy: PackageSelectionPolicyMode.EquivalentDedupe);
        AddPackage(equivalentBuyer, "P1", "L1", "SAME", 5);
        AddPackage(equivalentBuyer, "P2", "L2", "SAME", 5);
        await buyers.AddAsync(equivalentBuyer);

        var explicitBuyer = Buyer.Create(
            BuyerId.Create("B-EXPLICIT"),
            "Explicit Buyer",
            defaultPackageSelectionPolicy: PackageSelectionPolicyMode.ExplicitPick);
        AddPackage(explicitBuyer, "P1", "L1", "R1", 10);
        AddPackage(explicitBuyer, "P2", "L2", "R2", 10);
        await buyers.AddAsync(explicitBuyer);

        var inactiveBuyer = Buyer.Create(BuyerId.Create("B-INACTIVE"), "Inactive Package Buyer");
        var pkg = inactiveBuyer.AddPackage(BuyerPackageId.Create("P1"), status: ScopeStatus.Draft);
        inactiveBuyer.AddPackageLine(
            BuyerPackageId.Create("P1"),
            BuyerPackageLineId.Create("L1"),
            testItemId: TestItemId.Create("T1"),
            ruleSetRef: "R1",
            priority: 1);
        await buyers.AddAsync(inactiveBuyer);
        await context.SaveChangesAsync();

        var resolver = new PackageSelectionResolver(buyers, standards);

        var conflict = await resolver.ResolveAsync(new EvaluationRequest
        {
            TestItemId = "T1",
            BuyerId = "B-CONFLICT"
        });
        Assert.True(conflict.IsFailure);
        Assert.Equal(HostErrorCodes.ConfigurationConflict, conflict.Error!.Code);

        var explicitPick = await resolver.ResolveAsync(new EvaluationRequest
        {
            TestItemId = "T1",
            BuyerId = "B-CONFLICT",
            PackageSelections = new[] { new PackageSelectionInput("P2", "L2") }
        });
        Assert.True(explicitPick.IsSuccess, explicitPick.Error?.Message);
        var explicitDecision = Assert.Single(explicitPick.Value!.Decisions);
        Assert.Equal("P2", explicitDecision.PackageId);
        Assert.Equal("L2", explicitDecision.PackageLineId);
        Assert.Equal("Explicit", explicitDecision.SelectedBy);

        var priority = await resolver.ResolveAsync(new EvaluationRequest
        {
            TestItemId = "T1",
            BuyerId = "B-PRIORITY"
        });
        Assert.True(priority.IsSuccess, priority.Error?.Message);
        var priorityDecision = Assert.Single(priority.Value!.Decisions);
        Assert.Equal("P2", priorityDecision.PackageId);
        Assert.Equal("Priority", priorityDecision.SelectedBy);

        var equivalent = await resolver.ResolveAsync(new EvaluationRequest
        {
            TestItemId = "T1",
            BuyerId = "B-EQUIV"
        });
        Assert.True(equivalent.IsSuccess, equivalent.Error?.Message);
        var equivalentDecision = Assert.Single(equivalent.Value!.Decisions);
        Assert.Equal("P1", equivalentDecision.PackageId);
        Assert.Equal("EquivalentDedupe", equivalentDecision.SelectedBy);

        var explicitRequired = await resolver.ResolveAsync(new EvaluationRequest
        {
            TestItemId = "T1",
            BuyerId = "B-EXPLICIT"
        });
        Assert.True(explicitRequired.IsFailure);
        Assert.Equal(HostErrorCodes.ConfigurationConflict, explicitRequired.Error!.Code);

        var inactive = await resolver.ResolveAsync(new EvaluationRequest
        {
            TestItemId = "T1",
            BuyerId = "B-INACTIVE",
            PackageSelections = new[] { new PackageSelectionInput("P1", "L1") }
        });
        Assert.True(inactive.IsFailure);
        Assert.Equal(HostErrorCodes.DomainRuleViolation, inactive.Error!.Code);
    }

    /// <summary>验证标准贡献声明的依赖输入缺少提供者时计划解析返回 MissingProducer。</summary>
    [Fact]
    public async Task Orchestrator_ReturnsMissingProducerWhenRequiredInputHasNoProvider()
    {
        var databaseName = Guid.NewGuid().ToString("N");
        var options = new DbContextOptionsBuilder<HostDbContext>()
            .UseInMemoryDatabase(databaseName)
            .Options;
        var clock = new MutableClock(new DateTime(2026, 12, 24, 13, 0, 0, DateTimeKind.Utc));
        using var context = new HostDbContext(options, clock);

        var testItems = new TestItemRepository(context);
        var standards = new StandardRepository(context);
        var families = new StandardFamilyRepository(context);
        var buyers = new BuyerRepository(context);
        var publications = new RuleSetPublicationRepository(context);
        var bindings = new TestItemStandardBindingRepository(context);
        var requirementPolicies = new RequirementPolicyRepository(context);
        var applicabilityPolicies = new ApplicabilityPolicyRepository(context);

        await testItems.AddAsync(TestItem.Create(
            TestItemId.Create("DIM_003"),
            "Missing Input",
            "缺失输入",
            null,
            TestGroup.Physics,
            status: TestItemStatus.Active));

        var standard = Standard.Create(
            StandardId.Create("ISO-0001"),
            "Requires external input",
            ruleSetRef: "Standard:ISO-0001@1.0.0",
            status: ScopeStatus.Active);
        standard.SetContribution(
            "ResultParam",
            isDefaultProducer: true,
            priority: 10,
            requiredInputs: new[] { "MissingInput" });
        await standards.AddAsync(standard);
        await context.SaveChangesAsync();

        var orchestrator = CreateOrchestrator(
            testItems,
            standards,
            families,
            buyers,
            publications,
            bindings,
            requirementPolicies,
            applicabilityPolicies,
            new ParamDefinitionRepository(context),
            context,
            clock);

        var result = await orchestrator.EvaluateAsync(new EvaluationRequest
        {
            TestItemId = "DIM_003",
            StandardIds = new[] { "ISO-0001" }
        });

        Assert.True(result.IsFailure);
        Assert.Equal(HostErrorCodes.MissingProducer, result.Error!.Code);
        Assert.Contains(result.Error.Details!, detail => detail.Contains("MissingInput"));
    }

    /// <summary>验证需求组 N/A 不展开需求、参数 N/A 写入字面量并保留适用性决策。</summary>
    [Fact]
    public async Task Orchestrator_AppliesRequirementGroupAndParameterNotApplicable()
    {
        var databaseName = Guid.NewGuid().ToString("N");
        var options = new DbContextOptionsBuilder<HostDbContext>()
            .UseInMemoryDatabase(databaseName)
            .Options;
        var clock = new MutableClock(new DateTime(2026, 12, 24, 14, 0, 0, DateTimeKind.Utc));
        using var context = new HostDbContext(options, clock);

        var testItems = new TestItemRepository(context);
        var standards = new StandardRepository(context);
        var families = new StandardFamilyRepository(context);
        var buyers = new BuyerRepository(context);
        var publications = new RuleSetPublicationRepository(context);
        var bindings = new TestItemStandardBindingRepository(context);
        var requirementPolicies = new RequirementPolicyRepository(context);
        var applicabilityPolicies = new ApplicabilityPolicyRepository(context);

        var testItem = TestItem.Create(
            TestItemId.Create("DIM_004"),
            "Group and Parameter NA",
            "组与参数级 N/A",
            null,
            TestGroup.Physics,
            status: TestItemStatus.Active);
        testItem.AddRequirementGroup("Base");
        testItem.AddRequirement("Base", "ParamA");
        testItem.AddRequirementGroup("Conditional");
        testItem.AddRequirement("Conditional", "ParamB");
        await testItems.AddAsync(testItem);

        var groupPolicy = ApplicabilityPolicy.Create(
            "GroupExclusion",
            RuleSetScopeType.TestItem,
            "DIM_004",
            ApplicabilityTargetType.RequirementGroup,
            "Conditional",
            Comparison("Feature", "Equal", "true"),
            ApplicabilityOutcome.NotApplicable,
            "GROUP_NOT_APPLICABLE",
            "Group excluded.",
            "1.0");
        groupPolicy.ChangeStatus(ScopeStatus.Active);
        await applicabilityPolicies.AddAsync(groupPolicy);

        var parameterPolicy = ApplicabilityPolicy.Create(
            "ParameterExclusion",
            RuleSetScopeType.TestItem,
            "DIM_004",
            ApplicabilityTargetType.Parameter,
            "ParamA",
            Comparison("Feature", "Equal", "true"),
            ApplicabilityOutcome.NotApplicable,
            "PARAM_NOT_APPLICABLE",
            "Parameter excluded.",
            "1.0");
        parameterPolicy.ChangeStatus(ScopeStatus.Active);
        await applicabilityPolicies.AddAsync(parameterPolicy);
        await context.SaveChangesAsync();

        var orchestrator = CreateOrchestrator(
            testItems,
            standards,
            families,
            buyers,
            publications,
            bindings,
            requirementPolicies,
            applicabilityPolicies,
            new ParamDefinitionRepository(context),
            context,
            clock);

        var result = await orchestrator.EvaluateAsync(new EvaluationRequest
        {
            TestItemId = "DIM_004",
            Inputs = new Dictionary<string, object?> { ["Feature"] = true }
        });

        Assert.True(result.IsSuccess, result.Error?.Message);
        var run = result.Value!;
        Assert.Equal(EvaluationOutcome.Completed, run.Outcome);
        Assert.NotNull(run.Plan);
        Assert.Empty(run.Plan!.Layers);
        Assert.Equal(2, run.Plan.Requirements.Count);
        var paramA = Assert.Single(run.Plan.Requirements, item => item.ParamName == "ParamA");
        Assert.Equal("Base", paramA.GroupKey);
        Assert.True(paramA.IsNotApplicable);
        var paramB = Assert.Single(run.Plan.Requirements, item => item.ParamName == "ParamB");
        Assert.Equal("Conditional", paramB.GroupKey);
        Assert.True(paramB.IsNotApplicable);

        Assert.Equal("N/A", run.Parameters["ParamA"]);
        Assert.Equal("N/A", run.Parameters["ParamB"]);
        Assert.Equal(2, run.Validation.Items.Count);
        Assert.All(run.Validation.Items, validationItem =>
        {
            Assert.Equal(RequirementValidationStatus.NotApplicable, validationItem.Status);
            Assert.Equal(RequirementMissingReason.NotApplicable, validationItem.MissingReason);
            Assert.Equal(RequirementValueSource.NotApplicable, validationItem.Source);
            Assert.Equal("N/A", validationItem.Value);
            Assert.False(validationItem.RequiresManualReview);
        });
        Assert.False(run.Validation.RequiresManualReview);
        Assert.Equal(ValidationStatus.Valid, run.Validation.Status);
        Assert.Contains(run.ParameterResolutions, resolution =>
            resolution.ParamName == "ParamA" &&
            resolution.SourceLayerKey == "ApplicabilityPolicy" &&
            Equals(resolution.Value, "N/A"));
        Assert.Contains(run.ParameterResolutions, resolution =>
            resolution.ParamName == "ParamB" &&
            resolution.SourceLayerKey == "ApplicabilityPolicy" &&
            Equals(resolution.Value, "N/A"));
        Assert.Contains(run.ApplicabilityDecisions, decision =>
            decision.TargetType == ApplicabilityTargetType.RequirementGroup &&
            decision.TargetKey == "Conditional" &&
            decision.Outcome == ApplicabilityDecisionOutcome.NotApplicable);
        Assert.Contains(run.ApplicabilityDecisions, decision =>
            decision.TargetType == ApplicabilityTargetType.Parameter &&
            decision.TargetKey == "ParamA" &&
            decision.Outcome == ApplicabilityDecisionOutcome.NotApplicable);
        Assert.Contains(run.ApplicabilityDecisions, decision =>
            decision.TargetType == ApplicabilityTargetType.TestItem &&
            decision.Outcome == ApplicabilityDecisionOutcome.Applicable);
    }

    /// <summary>验证中性请求校验与缺失实体映射到稳定错误码。</summary>
    [Fact]
    public async Task Orchestrator_ValidatesRequestsAndMissingEntities()
    {
        var databaseName = Guid.NewGuid().ToString("N");
        var options = new DbContextOptionsBuilder<HostDbContext>()
            .UseInMemoryDatabase(databaseName)
            .Options;
        var clock = new MutableClock(new DateTime(2026, 12, 24, 15, 0, 0, DateTimeKind.Utc));
        using var context = new HostDbContext(options, clock);

        var testItems = new TestItemRepository(context);
        var standards = new StandardRepository(context);
        var families = new StandardFamilyRepository(context);
        var buyers = new BuyerRepository(context);
        var publications = new RuleSetPublicationRepository(context);
        var bindings = new TestItemStandardBindingRepository(context);
        var requirementPolicies = new RequirementPolicyRepository(context);
        var applicabilityPolicies = new ApplicabilityPolicyRepository(context);

        var orchestrator = CreateOrchestrator(
            testItems,
            standards,
            families,
            buyers,
            publications,
            bindings,
            requirementPolicies,
            applicabilityPolicies,
            new ParamDefinitionRepository(context),
            context,
            clock);

        var invalid = await orchestrator.EvaluateAsync(new EvaluationRequest { TestItemId = " " });
        Assert.True(invalid.IsFailure);
        Assert.Equal(HostErrorCodes.InvalidRequest, invalid.Error!.Code);

        var missingItem = await orchestrator.EvaluateAsync(new EvaluationRequest { TestItemId = "NO_ITEM" });
        Assert.True(missingItem.IsFailure);
        Assert.Equal(HostErrorCodes.NotFound, missingItem.Error!.Code);

        await testItems.AddAsync(TestItem.Create(
            TestItemId.Create("DIM_005"),
            "Existing",
            "存在",
            null,
            TestGroup.Physics,
            status: TestItemStatus.Active));
        await context.SaveChangesAsync();

        var missingBuyer = await orchestrator.EvaluateAsync(new EvaluationRequest
        {
            TestItemId = "DIM_005",
            BuyerId = "NO_BUYER"
        });
        Assert.True(missingBuyer.IsFailure);
        Assert.Equal(HostErrorCodes.NotFound, missingBuyer.Error!.Code);

        var missingStandard = await orchestrator.EvaluateAsync(new EvaluationRequest
        {
            TestItemId = "DIM_005",
            StandardIds = new[] { "NO_STANDARD" }
        });
        Assert.True(missingStandard.IsFailure);
        Assert.Equal(HostErrorCodes.NotFound, missingStandard.Error!.Code);
    }

    /// <summary>
    /// 验证 P8-01 需求验收：输入/规则满足、UseDefault 正常补值与失败兜底、
    /// RequireInput/FailValidation 缺失标记人工裁定、可选需求未产出。
    /// </summary>
    [Fact]
    public async Task Orchestrator_ValidatesRequirementsAndAppliesDefaults()
    {
        var databaseName = Guid.NewGuid().ToString("N");
        var options = new DbContextOptionsBuilder<HostDbContext>()
            .UseInMemoryDatabase(databaseName)
            .Options;
        var clock = new MutableClock(new DateTime(2026, 12, 24, 16, 0, 0, DateTimeKind.Utc));
        using var context = new HostDbContext(options, clock);

        var testItems = new TestItemRepository(context);
        var standards = new StandardRepository(context);
        var families = new StandardFamilyRepository(context);
        var buyers = new BuyerRepository(context);
        var publications = new RuleSetPublicationRepository(context);
        var bindings = new TestItemStandardBindingRepository(context);
        var requirementPolicies = new RequirementPolicyRepository(context);
        var applicabilityPolicies = new ApplicabilityPolicyRepository(context);

        var testItem = TestItem.Create(
            TestItemId.Create("DIM_010"),
            "Requirement Validation",
            "需求验收",
            null,
            TestGroup.Physics,
            status: TestItemStatus.Active);
        testItem.AddRequirementGroup("Base");
        testItem.AddRequirement("Base", "NormalDefault", true, RequirementMissingPolicy.UseDefault, defaultValue: "DEFAULT");
        testItem.AddRequirement("Base", "FallbackDefault", true, RequirementMissingPolicy.UseDefault, defaultValue: 99);
        testItem.AddRequirement("Base", "UnknownDefault", true, RequirementMissingPolicy.UseDefault, defaultValue: "UNKNOWN_DEFAULT");
        testItem.AddRequirement("Base", "InputParam", true, RequirementMissingPolicy.RequireInput);
        testItem.AddRequirement("Base", "MissingRequired", true, RequirementMissingPolicy.RequireInput);
        testItem.AddRequirement("Base", "FailParam", true, RequirementMissingPolicy.FailValidation);
        testItem.AddRequirement("Base", "OptionalParam", false, RequirementMissingPolicy.RequireInput);
        testItem.AddRequirement("Base", "ProducedParam", true, RequirementMissingPolicy.RequireInput);
        await testItems.AddAsync(testItem);

        var standard = Standard.Create(
            StandardId.Create("ISO-P801"),
            "Requirement validation standard",
            ruleSetRef: "Standard:ISO-P801@1.0.0",
            status: ScopeStatus.Active);
        await standards.AddAsync(standard);

        var standardRule =
            $"{{\"ruleId\":\"R-801\",\"priority\":10,\"condition\":{Comparison("Run", "Equal", "true")}," +
            $"\"actions\":[{{\"targetParameter\":\"ProducedParam\",\"value\":{{\"$type\":\"literal\",\"value\":\"ok\"}}}}," +
            $"{FieldAction("FallbackDefault", "AbsentValue", isRequired: true)}]}}";
        await AddPublicationAsync(
            context,
            publications,
            clock,
            RuleSetScopeType.Standard,
            "ISO-P801",
            "1.0.0",
            RuleSetJson(
                "1.0.0",
                standardRule,
                Rule(
                    "R-802",
                    20,
                    Comparison("AbsentCondition", "Equal", "true"),
                    ("UnknownDefault", "\"never\""))));
        await context.SaveChangesAsync();

        var orchestrator = CreateOrchestrator(
            testItems,
            standards,
            families,
            buyers,
            publications,
            bindings,
            requirementPolicies,
            applicabilityPolicies,
            new ParamDefinitionRepository(context),
            context,
            clock);

        var result = await orchestrator.EvaluateAsync(new EvaluationRequest
        {
            TestItemId = "DIM_010",
            StandardIds = new[] { "ISO-P801" },
            Inputs = new Dictionary<string, object?>
            {
                ["Run"] = true,
                ["InputParam"] = 42
            }
        });

        Assert.True(result.IsSuccess, result.Error?.Message);
        var run = result.Value!;
        Assert.Equal(EvaluationOutcome.Completed, run.Outcome);
        Assert.Equal(ValidationStatus.NeedsManualReview, run.Validation.Status);
        Assert.True(run.Validation.RequiresManualReview);

        Assert.Equal("DEFAULT", run.Parameters["NormalDefault"]);
        Assert.Equal(99, run.Parameters["FallbackDefault"]);
        Assert.Equal("UNKNOWN_DEFAULT", run.Parameters["UnknownDefault"]);
        Assert.Equal("ok", run.Parameters["ProducedParam"]);
        Assert.False(run.Parameters.ContainsKey("MissingRequired"));
        Assert.False(run.Parameters.ContainsKey("FailParam"));
        Assert.Contains(run.ParameterResolutions, resolution =>
            resolution.ParamName == "NormalDefault" &&
            resolution.SourceLayerKey == "RequirementDefault" &&
            Equals(resolution.Value, "DEFAULT"));
        Assert.Contains(run.ParameterResolutions, resolution =>
            resolution.ParamName == "FallbackDefault" &&
            resolution.SourceLayerKey == "RequirementDefault" &&
            Equals(resolution.Value, 99));

        var normalDefault = SingleValidationItem(run, "NormalDefault");
        Assert.Equal(RequirementValidationStatus.FilledByDefault, normalDefault.Status);
        Assert.Equal(RequirementMissingReason.DefaultApplied, normalDefault.MissingReason);
        Assert.Equal(RequirementValueSource.Default, normalDefault.Source);
        Assert.False(normalDefault.RequiresManualReview);

        var fallbackDefault = SingleValidationItem(run, "FallbackDefault");
        Assert.Equal(RequirementValidationStatus.FallbackDefaultApplied, fallbackDefault.Status);
        Assert.Equal(RequirementMissingReason.RequiredAssignmentSkipped, fallbackDefault.MissingReason);
        Assert.Equal(RequirementValueSource.Default, fallbackDefault.Source);
        Assert.True(fallbackDefault.RequiresManualReview);

        var unknownDefault = SingleValidationItem(run, "UnknownDefault");
        Assert.Equal(RequirementValidationStatus.FallbackDefaultApplied, unknownDefault.Status);
        Assert.Equal(RequirementMissingReason.ConditionUnknown, unknownDefault.MissingReason);
        Assert.Equal(RequirementValueSource.Default, unknownDefault.Source);
        Assert.Equal("UNKNOWN_DEFAULT", unknownDefault.Value);
        Assert.True(unknownDefault.RequiresManualReview);

        var inputParam = SingleValidationItem(run, "InputParam");
        Assert.Equal(RequirementValidationStatus.SatisfiedByInput, inputParam.Status);
        Assert.Equal(RequirementValueSource.Input, inputParam.Source);
        Assert.Equal(42, inputParam.Value);
        Assert.False(inputParam.RequiresManualReview);

        var missingRequired = SingleValidationItem(run, "MissingRequired");
        Assert.Equal(RequirementValidationStatus.MissingRequired, missingRequired.Status);
        Assert.Equal(RequirementMissingReason.InputNotProvided, missingRequired.MissingReason);
        Assert.True(missingRequired.RequiresManualReview);

        var failParam = SingleValidationItem(run, "FailParam");
        Assert.Equal(RequirementValidationStatus.FailedValidation, failParam.Status);
        Assert.Equal(RequirementMissingReason.NoRuleProduced, failParam.MissingReason);
        Assert.True(failParam.RequiresManualReview);

        var optionalParam = SingleValidationItem(run, "OptionalParam");
        Assert.Equal(RequirementValidationStatus.OptionalNotProduced, optionalParam.Status);
        Assert.Equal(RequirementMissingReason.InputNotProvided, optionalParam.MissingReason);
        Assert.False(optionalParam.RequiresManualReview);

        var producedParam = SingleValidationItem(run, "ProducedParam");
        Assert.Equal(RequirementValidationStatus.SatisfiedByRule, producedParam.Status);
        Assert.Equal(RequirementValueSource.Rule, producedParam.Source);
        Assert.Equal("Standard:ISO-P801", producedParam.SourceLayerKey);
        Assert.Equal("Standard:ISO-P801@1.0.0", producedParam.RuleSetReference);
        Assert.Equal("ok", producedParam.Value);
        Assert.False(producedParam.RequiresManualReview);
    }

    /// <summary>
    /// 验证 UseSupplementRule 严格来源判定：SourcePreference 过滤、冲突标记、
    /// 被其他层覆盖、未产出、无绑定等情形均进入人工裁定。
    /// </summary>
    [Fact]
    public async Task Orchestrator_ValidatesUseSupplementRuleStrictly()
    {
        var databaseName = Guid.NewGuid().ToString("N");
        var options = new DbContextOptionsBuilder<HostDbContext>()
            .UseInMemoryDatabase(databaseName)
            .Options;
        var clock = new MutableClock(new DateTime(2026, 12, 24, 17, 0, 0, DateTimeKind.Utc));
        using var context = new HostDbContext(options, clock);

        var testItems = new TestItemRepository(context);
        var standards = new StandardRepository(context);
        var families = new StandardFamilyRepository(context);
        var buyers = new BuyerRepository(context);
        var publications = new RuleSetPublicationRepository(context);
        var bindings = new TestItemStandardBindingRepository(context);
        var requirementPolicies = new RequirementPolicyRepository(context);
        var applicabilityPolicies = new ApplicabilityPolicyRepository(context);

        var testItem = TestItem.Create(
            TestItemId.Create("DIM_020"),
            "Supplement Validation",
            "补充规则验收",
            null,
            TestGroup.Physics,
            status: TestItemStatus.Active);
        testItem.AddRequirementGroup("Base");
        testItem.AddRequirement("Base", "SupplementParam", true, RequirementMissingPolicy.UseSupplementRule);
        testItem.AddRequirement("Base", "ConflictParam", true, RequirementMissingPolicy.UseSupplementRule);
        testItem.AddRequirement("Base", "OverriddenParam", true, RequirementMissingPolicy.UseSupplementRule);
        testItem.AddRequirement(
            "Base",
            "PrefParam",
            true,
            RequirementMissingPolicy.UseSupplementRule,
            sourcePreference: "ISO-S2");
        testItem.AddRequirement("Base", "MissingSupplement", true, RequirementMissingPolicy.UseSupplementRule);
        testItem.AddRequirement(
            "Base",
            "PrefMissing",
            true,
            RequirementMissingPolicy.UseSupplementRule,
            sourcePreference: "NO-STD");
        await testItems.AddAsync(testItem);

        var standard1 = Standard.Create(
            StandardId.Create("ISO-S1"),
            "Supplement standard 1",
            ruleSetRef: "Standard:ISO-S1@1.0.0",
            status: ScopeStatus.Active);
        var standard2 = Standard.Create(
            StandardId.Create("ISO-S2"),
            "Supplement standard 2",
            status: ScopeStatus.Active);
        await standards.AddAsync(standard1);
        await standards.AddAsync(standard2);

        await bindings.AddAsync(TestItemStandardBinding.Create(
            TestItemId.Create("DIM_020"),
            StandardId.Create("ISO-S1"),
            null,
            "TestItemStandardBinding:DIM_020:ISO-S1@1.0.0",
            null,
            10,
            ScopeStatus.Active,
            null));
        await bindings.AddAsync(TestItemStandardBinding.Create(
            TestItemId.Create("DIM_020"),
            StandardId.Create("ISO-S2"),
            null,
            "TestItemStandardBinding:DIM_020:ISO-S2@1.0.0",
            null,
            10,
            ScopeStatus.Active,
            null));

        await AddPublicationAsync(
            context,
            publications,
            clock,
            RuleSetScopeType.TestItemStandardBinding,
            "DIM_020:ISO-S1",
            "1.0.0",
            RuleSetJson(
                "1.0.0",
                Rule(
                    "R-S1",
                    10,
                    Comparison("Run", "Equal", "true"),
                    ("SupplementParam", "\"from-s1\""),
                    ("ConflictParam", "\"s1-value\""),
                    ("OverriddenParam", "\"from-supplement\""),
                    ("PrefParam", "\"pref-s1\""))));
        await AddPublicationAsync(
            context,
            publications,
            clock,
            RuleSetScopeType.TestItemStandardBinding,
            "DIM_020:ISO-S2",
            "1.0.0",
            RuleSetJson(
                "1.0.0",
                Rule(
                    "R-S2",
                    10,
                    Comparison("Run", "Equal", "true"),
                    ("ConflictParam", "\"s2-value\""),
                    ("PrefParam", "\"pref-s2\""))));
        await AddPublicationAsync(
            context,
            publications,
            clock,
            RuleSetScopeType.Standard,
            "ISO-S1",
            "1.0.0",
            RuleSetJson(
                "1.0.0",
                Rule(
                    "R-STD",
                    10,
                    Comparison("Run", "Equal", "true"),
                    ("OverriddenParam", "\"from-standard\""))));
        await context.SaveChangesAsync();

        var orchestrator = CreateOrchestrator(
            testItems,
            standards,
            families,
            buyers,
            publications,
            bindings,
            requirementPolicies,
            applicabilityPolicies,
            new ParamDefinitionRepository(context),
            context,
            clock);

        var result = await orchestrator.EvaluateAsync(new EvaluationRequest
        {
            TestItemId = "DIM_020",
            StandardIds = new[] { "ISO-S1", "ISO-S2" },
            Inputs = new Dictionary<string, object?> { ["Run"] = true }
        });

        Assert.True(result.IsSuccess, result.Error?.Message);
        var run = result.Value!;
        Assert.Equal(EvaluationOutcome.Completed, run.Outcome);
        Assert.Equal(ValidationStatus.NeedsManualReview, run.Validation.Status);
        Assert.True(run.Validation.RequiresManualReview);

        var supplementItem = SingleValidationItem(run, "SupplementParam");
        Assert.Equal(RequirementValidationStatus.SatisfiedBySupplementRule, supplementItem.Status);
        Assert.Equal(RequirementValueSource.SupplementRule, supplementItem.Source);
        Assert.Equal("TestItemStandardBinding:DIM_020:ISO-S1", supplementItem.SourceLayerKey);
        Assert.Equal("TestItemStandardBinding:DIM_020:ISO-S1@1.0.0", supplementItem.RuleSetReference);
        Assert.Equal("from-s1", supplementItem.Value);
        Assert.False(supplementItem.RequiresManualReview);

        var conflictItem = SingleValidationItem(run, "ConflictParam");
        Assert.Equal(RequirementValidationStatus.SupplementConflict, conflictItem.Status);
        Assert.Equal(RequirementMissingReason.SupplementConflict, conflictItem.MissingReason);
        Assert.True(conflictItem.RequiresManualReview);
        Assert.Equal("s2-value", conflictItem.Value);

        var overriddenItem = SingleValidationItem(run, "OverriddenParam");
        Assert.Equal(RequirementValidationStatus.MissingRequired, overriddenItem.Status);
        Assert.Equal(RequirementMissingReason.SupplementProducedButOverridden, overriddenItem.MissingReason);
        Assert.True(overriddenItem.RequiresManualReview);
        Assert.Equal("from-standard", overriddenItem.Value);

        var prefItem = SingleValidationItem(run, "PrefParam");
        Assert.Equal(RequirementValidationStatus.SatisfiedBySupplementRule, prefItem.Status);
        Assert.Equal("pref-s2", prefItem.Value);
        Assert.Equal("TestItemStandardBinding:DIM_020:ISO-S2", prefItem.SourceLayerKey);
        Assert.False(prefItem.RequiresManualReview);

        var missingSupplementItem = SingleValidationItem(run, "MissingSupplement");
        Assert.Equal(RequirementValidationStatus.MissingRequired, missingSupplementItem.Status);
        Assert.Equal(RequirementMissingReason.SupplementLayerNotMatched, missingSupplementItem.MissingReason);
        Assert.True(missingSupplementItem.RequiresManualReview);

        var prefMissingItem = SingleValidationItem(run, "PrefMissing");
        Assert.Equal(RequirementValidationStatus.MissingRequired, prefMissingItem.Status);
        Assert.Equal(RequirementMissingReason.SupplementPreferenceNotFound, prefMissingItem.MissingReason);
        Assert.True(prefMissingItem.RequiresManualReview);

        // 无任何绑定补充层时区分 SupplementBindingMissing。
        var noBindingItem = TestItem.Create(
            TestItemId.Create("DIM_021"),
            "No Binding Supplement",
            "无绑定补充",
            null,
            TestGroup.Physics,
            status: TestItemStatus.Active);
        noBindingItem.AddRequirementGroup("Base");
        noBindingItem.AddRequirement("Base", "NoBindingParam", true, RequirementMissingPolicy.UseSupplementRule);
        await testItems.AddAsync(noBindingItem);
        await context.SaveChangesAsync();

        var noBindingResult = await orchestrator.EvaluateAsync(new EvaluationRequest { TestItemId = "DIM_021" });
        Assert.True(noBindingResult.IsSuccess, noBindingResult.Error?.Message);
        Assert.Equal(ValidationStatus.NeedsManualReview, noBindingResult.Value!.Validation.Status);
        var noBindingItemValidation = SingleValidationItem(noBindingResult.Value, "NoBindingParam");
        Assert.Equal(RequirementValidationStatus.MissingRequired, noBindingItemValidation.Status);
        Assert.Equal(RequirementMissingReason.SupplementBindingMissing, noBindingItemValidation.MissingReason);
        Assert.True(noBindingItemValidation.RequiresManualReview);
    }

    /// <summary>
    /// 验证 P8-02 最终生成参数按 ParamDefinition 校验：类型安全转换不修改值、
    /// 允许值忽略大小写、精度超限、未知/未激活定义、默认值校验与 N/A 跳过。
    /// </summary>
    [Fact]
    public async Task Orchestrator_ValidatesGeneratedParametersAgainstDefinitions()
    {
        var databaseName = Guid.NewGuid().ToString("N");
        var options = new DbContextOptionsBuilder<HostDbContext>()
            .UseInMemoryDatabase(databaseName)
            .Options;
        var clock = new MutableClock(new DateTime(2026, 12, 24, 18, 0, 0, DateTimeKind.Utc));
        using var context = new HostDbContext(options, clock);

        var testItems = new TestItemRepository(context);
        var standards = new StandardRepository(context);
        var families = new StandardFamilyRepository(context);
        var buyers = new BuyerRepository(context);
        var publications = new RuleSetPublicationRepository(context);
        var bindings = new TestItemStandardBindingRepository(context);
        var requirementPolicies = new RequirementPolicyRepository(context);
        var applicabilityPolicies = new ApplicabilityPolicyRepository(context);
        var paramDefinitions = new ParamDefinitionRepository(context);

        var testItem = TestItem.Create(
            TestItemId.Create("DIM_030"),
            "Parameter Definitions Validation",
            "参数定义验收",
            null,
            TestGroup.Physics,
            status: TestItemStatus.Active);
        testItem.AddRequirementGroup("Base");
        testItem.AddRequirement("Base", "DefaultParam", true, RequirementMissingPolicy.UseDefault, defaultValue: 7);
        await testItems.AddAsync(testItem);

        var standard = Standard.Create(
            StandardId.Create("ISO-P802"),
            "Parameter definition validation standard",
            ruleSetRef: "Standard:ISO-P802@1.0.0",
            status: ScopeStatus.Active);
        await standards.AddAsync(standard);

        await AddActiveParamDefinitionAsync(paramDefinitions, "ValidString", ParamValueType.String, allowedValues: new object?[] { "hello", "world" });
        await AddActiveParamDefinitionAsync(paramDefinitions, "ValidNumber", ParamValueType.Number, precision: 1);
        await AddActiveParamDefinitionAsync(paramDefinitions, "PrecisionTooHigh", ParamValueType.Number, precision: 2);
        await AddActiveParamDefinitionAsync(paramDefinitions, "AllowedValueBad", ParamValueType.String, allowedValues: new object?[] { "ok", "good" });
        await AddActiveParamDefinitionAsync(paramDefinitions, "TypeMismatch", ParamValueType.Number);
        await AddActiveParamDefinitionAsync(paramDefinitions, "SafeNumber", ParamValueType.Number, precision: 0);
        await AddActiveParamDefinitionAsync(paramDefinitions, "SafeBoolean", ParamValueType.Boolean);
        await AddActiveParamDefinitionAsync(paramDefinitions, "DefaultParam", ParamValueType.Number, precision: 0);
        var inactiveDefinition = ParamDefinition.Create(
            ParamDefinitionId.Create("InactiveParam"),
            ParamValueType.String);
        await paramDefinitions.AddAsync(inactiveDefinition);

        await AddPublicationAsync(
            context,
            publications,
            clock,
            RuleSetScopeType.Standard,
            "ISO-P802",
            "1.0.0",
            RuleSetJson(
                "1.0.0",
                Rule(
                    "R-P802",
                    10,
                    Comparison("Run", "Equal", "true"),
                    ("ValidString", "\"Hello\""),
                    ("ValidNumber", "5"),
                    ("PrecisionTooHigh", "1.2345"),
                    ("AllowedValueBad", "\"INVALID\""),
                    ("TypeMismatch", "\"not-a-number\""),
                    ("SafeNumber", "\"42\""),
                    ("SafeBoolean", "\"TRUE\""),
                    ("UnknownParam", "\"anything\""),
                    ("InactiveParam", "\"x\""))));

        var naPolicy = ApplicabilityPolicy.Create(
            "ParameterNa",
            RuleSetScopeType.TestItem,
            "DIM_030",
            ApplicabilityTargetType.Parameter,
            "NaParam",
            Comparison("Run", "Equal", "true"),
            ApplicabilityOutcome.NotApplicable,
            "PARAM_NOT_APPLICABLE",
            "Parameter is N/A.",
            "1.0");
        naPolicy.ChangeStatus(ScopeStatus.Active);
        await applicabilityPolicies.AddAsync(naPolicy);
        await context.SaveChangesAsync();

        var orchestrator = CreateOrchestrator(
            testItems,
            standards,
            families,
            buyers,
            publications,
            bindings,
            requirementPolicies,
            applicabilityPolicies,
            paramDefinitions,
            context,
            clock);

        var result = await orchestrator.EvaluateAsync(new EvaluationRequest
        {
            TestItemId = "DIM_030",
            StandardIds = new[] { "ISO-P802" },
            Inputs = new Dictionary<string, object?> { ["Run"] = true }
        });

        Assert.True(result.IsSuccess, result.Error?.Message);
        var run = result.Value!;
        Assert.Equal(EvaluationOutcome.Completed, run.Outcome);
        Assert.Equal(ValidationStatus.NeedsManualReview, run.Validation.Status);
        Assert.True(run.Validation.RequiresManualReview);
        Assert.IsType<string>(run.Parameters["SafeNumber"]);
        Assert.Equal("42", run.Parameters["SafeNumber"]);
        Assert.Equal("N/A", run.Parameters["NaParam"]);
        Assert.Equal(10, run.Validation.ParameterValidations.Count);
        Assert.DoesNotContain(
            run.Validation.ParameterValidations,
            item => string.Equals(item.ParamName, "NaParam", StringComparison.OrdinalIgnoreCase));

        var validString = SingleParameterValidation(run, "ValidString");
        Assert.Equal(ParameterValidationStatus.Valid, validString.Status);
        Assert.Equal(ParamValueType.String, validString.ExpectedType);
        Assert.Equal("String", validString.ActualType);
        Assert.Null(validString.ReasonCode);
        Assert.False(validString.RequiresManualReview);
        Assert.NotNull(validString.ExpectedAllowedValues);
        Assert.Equal(2, validString.ExpectedAllowedValues!.Count);

        var validNumber = SingleParameterValidation(run, "ValidNumber");
        Assert.Equal(ParameterValidationStatus.Valid, validNumber.Status);
        Assert.Equal(ParamValueType.Number, validNumber.ExpectedType);
        Assert.Equal(1, validNumber.ExpectedPrecision);
        Assert.False(validNumber.RequiresManualReview);

        var safeNumber = SingleParameterValidation(run, "SafeNumber");
        Assert.Equal(ParameterValidationStatus.Valid, safeNumber.Status);
        Assert.Equal(ParamValueType.Number, safeNumber.ExpectedType);
        Assert.Equal("String", safeNumber.ActualType);
        Assert.Equal("42", safeNumber.Value);
        Assert.False(safeNumber.RequiresManualReview);

        var safeBoolean = SingleParameterValidation(run, "SafeBoolean");
        Assert.Equal(ParameterValidationStatus.Valid, safeBoolean.Status);
        Assert.Equal(ParamValueType.Boolean, safeBoolean.ExpectedType);
        Assert.Equal("TRUE", safeBoolean.Value);

        var precisionTooHigh = SingleParameterValidation(run, "PrecisionTooHigh");
        Assert.Equal(ParameterValidationStatus.PrecisionExceeded, precisionTooHigh.Status);
        Assert.Equal(2, precisionTooHigh.ExpectedPrecision);
        Assert.Equal(HostParameterValidationReasonCodes.PrecisionExceeded, precisionTooHigh.ReasonCode);
        Assert.Equal(1.2345m, Assert.IsType<decimal>(precisionTooHigh.Value));
        Assert.True(precisionTooHigh.RequiresManualReview);

        var allowedValueBad = SingleParameterValidation(run, "AllowedValueBad");
        Assert.Equal(ParameterValidationStatus.AllowedValueViolation, allowedValueBad.Status);
        Assert.Equal(HostParameterValidationReasonCodes.AllowedValueViolation, allowedValueBad.ReasonCode);
        Assert.NotNull(allowedValueBad.ExpectedAllowedValues);
        Assert.Equal(2, allowedValueBad.ExpectedAllowedValues!.Count);
        Assert.True(allowedValueBad.RequiresManualReview);

        var typeMismatch = SingleParameterValidation(run, "TypeMismatch");
        Assert.Equal(ParameterValidationStatus.TypeMismatch, typeMismatch.Status);
        Assert.Equal(ParamValueType.Number, typeMismatch.ExpectedType);
        Assert.Equal("String", typeMismatch.ActualType);
        Assert.Equal(HostParameterValidationReasonCodes.TypeMismatch, typeMismatch.ReasonCode);
        Assert.True(typeMismatch.RequiresManualReview);

        var unknownParam = SingleParameterValidation(run, "UnknownParam");
        Assert.Equal(ParameterValidationStatus.DefinitionNotFound, unknownParam.Status);
        Assert.Null(unknownParam.ExpectedType);
        Assert.Equal(HostParameterValidationReasonCodes.DefinitionNotFound, unknownParam.ReasonCode);
        Assert.True(unknownParam.RequiresManualReview);

        var inactiveParam = SingleParameterValidation(run, "InactiveParam");
        Assert.Equal(ParameterValidationStatus.DefinitionInactive, inactiveParam.Status);
        Assert.Equal(ParamValueType.String, inactiveParam.ExpectedType);
        Assert.Equal(HostParameterValidationReasonCodes.DefinitionInactive, inactiveParam.ReasonCode);
        Assert.True(inactiveParam.RequiresManualReview);

        var defaultParam = SingleParameterValidation(run, "DefaultParam");
        Assert.Equal(ParameterValidationStatus.Valid, defaultParam.Status);
        Assert.Equal(ParamValueType.Number, defaultParam.ExpectedType);
        Assert.Equal("RequirementDefault", defaultParam.SourceLayerKey);
        Assert.False(defaultParam.RequiresManualReview);

        var requirementItem = SingleValidationItem(run, "DefaultParam");
        Assert.Equal(RequirementValidationStatus.FilledByDefault, requirementItem.Status);
        Assert.False(requirementItem.RequiresManualReview);
    }

    private static async Task AddActiveParamDefinitionAsync(
        ParamDefinitionRepository repository,
        string paramName,
        ParamValueType valueType,
        int? precision = null,
        IEnumerable<object?>? allowedValues = null)
    {
        var definition = ParamDefinition.Create(
            ParamDefinitionId.Create(paramName),
            valueType,
            precision: precision,
            allowedValues: allowedValues);
        definition.Activate();
        await repository.AddAsync(definition);
    }

    private static ParameterValidationItem SingleParameterValidation(EvaluationRunResult run, string paramName)
        => Assert.Single(
            run.Validation.ParameterValidations,
            item => string.Equals(item.ParamName, paramName, StringComparison.OrdinalIgnoreCase));

    private static RequirementValidationItem SingleValidationItem(EvaluationRunResult run, string paramName)
        => Assert.Single(
            run.Validation.Items,
            item => string.Equals(item.ParamName, paramName, StringComparison.OrdinalIgnoreCase));

    private static EvaluationOrchestrator CreateOrchestrator(
        TestItemRepository testItems,
        StandardRepository standards,
        StandardFamilyRepository families,
        BuyerRepository buyers,
        RuleSetPublicationRepository publications,
        TestItemStandardBindingRepository bindings,
        RequirementPolicyRepository requirementPolicies,
        ApplicabilityPolicyRepository applicabilityPolicies,
        ParamDefinitionRepository paramDefinitions,
        HostDbContext context,
        MutableClock clock)
    {
        var evaluator = new ConditionEvaluator();
        var provider = new ScopedRuleSetProvider(publications);
        var runtime = new ParamEngineRuntime(provider, evaluator);
        var packageResolver = new PackageSelectionResolver(buyers, standards);
        var applicabilityResolver = new ApplicabilityResolver(
            applicabilityPolicies,
            standards,
            evaluator,
            authorizer: null,
            bindings: bindings,
            clock: clock);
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
        return new EvaluationOrchestrator(packageResolver, applicabilityResolver, planResolver, runtime, paramDefinitions, clock);
    }

    private static async Task<RuleSetPublication> AddPublicationAsync(
        HostDbContext context,
        RuleSetPublicationRepository repository,
        MutableClock clock,
        RuleSetScopeType scopeType,
        string? scopeKey,
        string version,
        string json)
    {
        var publication = RuleSetPublication.Create(scopeType, scopeKey, version, "1.0", json);
        publication.Publish(clock.UtcNow, "seed");
        publication.Activate(clock.UtcNow, "seed");
        await repository.AddAsync(publication);
        await context.SaveChangesAsync();
        return publication;
    }

    private static void AddPackage(Buyer buyer, string packageId, string lineId, string ruleSetRef, int priority)
    {
        buyer.AddPackage(BuyerPackageId.Create(packageId), status: ScopeStatus.Active);
        buyer.AddPackageLine(
            BuyerPackageId.Create(packageId),
            BuyerPackageLineId.Create(lineId),
            testItemId: TestItemId.Create("T1"),
            ruleSetRef: ruleSetRef,
            priority: priority);
    }

    private static string RuleSetJson(string version, params string[] rules)
        => $"{{\"version\":\"{version}\",\"schemaVersion\":\"1.0\",\"rules\":[{string.Join(",", rules)}]}}";

    private static string Rule(
        string ruleId,
        int priority,
        string condition,
        params (string Target, string ValueJson)[] actions)
    {
        var actionJson = string.Join(
            ",",
            actions.Select(action =>
                $"{{\"targetParameter\":\"{action.Target}\",\"value\":{{\"$type\":\"literal\",\"value\":{action.ValueJson}}}}}"));
        return $"{{\"ruleId\":\"{ruleId}\",\"priority\":{priority},\"condition\":{condition},\"actions\":[{actionJson}]}}";
    }

    private static string Comparison(string fieldPath, string @operator, string literalJson)
        => $"{{\"$type\":\"comparison\",\"left\":{{\"$type\":\"field\",\"path\":\"{fieldPath}\"}},\"operator\":\"{@operator}\",\"right\":{{\"$type\":\"literal\",\"value\":{literalJson}}}}}";

    private static string FieldAction(string target, string fieldPath, bool isRequired = false)
        => $"{{\"targetParameter\":\"{target}\",\"value\":{{\"$type\":\"field\",\"path\":\"{fieldPath}\"}},\"isRequired\":{(isRequired ? "true" : "false")}}}";

    private sealed class MutableClock : IClock
    {
        public MutableClock(DateTime utcNow) => UtcNow = utcNow;
        public DateTime UtcNow { get; set; }
    }
}
