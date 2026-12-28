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

public sealed class CapabilityProviderResolutionTests
{
    [Fact]
    public async Task Orchestrator_ResolvesCapabilityProviderByBindingDefaultBeforeMainTestMethod()
    {
        await using var env = TestEnvironment.Create();
        await env.SeedDefinitionsAsync();
        await env.SeedPillingItemAsync(requiredCapability: "PreWashProcedure");
        await env.SeedWashProvidersAsync();
        await env.SeedMainPillingStandardAsync(requireWashCycles: true);
        await env.SeedModeRequirementPolicyAsync();

        var binding = TestItemStandardBinding.Create(
            TestItemId.Create("PILLING"),
            StandardId.Create("ISO-12945-2"),
            null,
            null,
            null,
            10,
            ScopeStatus.Active,
            null,
            new[] { new CapabilityProviderBinding("PreWashProcedure", "Standard:ISO-6330") });
        await env.Bindings.AddAsync(binding);
        await env.Context.SaveChangesAsync();

        var result = await env.Orchestrator.EvaluateAsync(new EvaluationRequest
        {
            TestItemId = "PILLING",
            StandardIds = new[] { "ISO-12945-2" },
            Inputs = new Dictionary<string, object?> { ["WashRequired"] = true }
        });

        Assert.True(result.IsSuccess, result.Error?.Message + " " + string.Join("; ", result.Error?.Details ?? Array.Empty<string>()));
        var run = result.Value!;
        Assert.Equal(5L, Convert.ToInt64(run.Parameters["WashCycles"]));
        Assert.Equal("Washed4", run.Parameters["PillingGrade"]);
        var decision = Assert.Single(run.Plan!.CapabilityProviderDecisions);
        Assert.Equal("PreWashProcedure", decision.Capability);
        Assert.Equal("Standard:ISO-6330", decision.SelectedProviderReference);
        Assert.Equal(HostCapabilitySelectionSources.BindingDefault, decision.SelectionSource);
        Assert.Equal("Standard:ISO-6330@1.0.0", decision.RuleSetReference);

        var layerKeys = run.Plan.Layers.Select(layer => layer.LayerKey).ToList();
        Assert.True(layerKeys.IndexOf("Standard:ISO-6330") < layerKeys.IndexOf("Standard:ISO-12945-2"));
        Assert.Contains(run.LayerExecutions, execution => execution.LayerKey == "Standard:ISO-6330");
        Assert.Equal(ValidationStatus.Valid, run.Validation.Status);
    }

    [Fact]
    public async Task Orchestrator_DoesNotResolveCapabilityProviderWhenRequiredGroupInactive()
    {
        await using var env = TestEnvironment.Create();
        await env.SeedDefinitionsAsync();
        await env.SeedPillingItemAsync(requiredCapability: "PreWashProcedure");
        await env.SeedWashProvidersAsync();
        await env.SeedMainPillingStandardAsync(requireWashCycles: false);
        await env.SeedModeRequirementPolicyAsync();

        var result = await env.Orchestrator.EvaluateAsync(new EvaluationRequest
        {
            TestItemId = "PILLING",
            StandardIds = new[] { "ISO-12945-2" },
            Inputs = new Dictionary<string, object?> { ["WashRequired"] = false }
        });

        Assert.True(result.IsSuccess, result.Error?.Message + " " + string.Join("; ", result.Error?.Details ?? Array.Empty<string>()));
        var run = result.Value!;
        Assert.Equal("Original4", run.Parameters["PillingGrade"]);
        Assert.Empty(run.Plan!.CapabilityProviderDecisions);
        Assert.DoesNotContain(run.Plan.Layers, layer => layer.LayerKey == "Standard:ISO-6330");
        Assert.All(run.LayerExecutions, execution => Assert.NotEqual("Standard:ISO-6330", execution.LayerKey));
    }

    [Fact]
    public async Task Orchestrator_PackageBindingWinsOverBindingDefaultAndExplicitRequestWinsOverPackage()
    {
        await using var env = TestEnvironment.Create();
        await env.SeedDefinitionsAsync();
        await env.SeedPillingItemAsync(requiredCapability: "PreWashProcedure");
        await env.SeedWashProvidersAsync();
        await env.SeedMainPillingStandardAsync(requireWashCycles: true);
        await env.SeedModeRequirementPolicyAsync();

        var binding = TestItemStandardBinding.Create(
            TestItemId.Create("PILLING"),
            StandardId.Create("ISO-12945-2"),
            null,
            null,
            null,
            10,
            ScopeStatus.Active,
            null,
            new[] { new CapabilityProviderBinding("PreWashProcedure", "Standard:ISO-6330") });
        await env.Bindings.AddAsync(binding);

        var buyer = Buyer.Create(BuyerId.Create("BUYER-CAP"), "Capability Buyer", status: ScopeStatus.Active);
        buyer.AddPackage(BuyerPackageId.Create("PKG-CAP"), "Capability Package", "CAP", "1.0", ScopeStatus.Active);
        buyer.AddPackageLine(
            BuyerPackageId.Create("PKG-CAP"),
            BuyerPackageLineId.Create("L-CAP"),
            testItemId: TestItemId.Create("PILLING"),
            capabilityBindings: new[] { new CapabilityProviderBinding("PreWashProcedure", "Standard:AATCC-135") });
        await env.Buyers.AddAsync(buyer);
        await env.Context.SaveChangesAsync();

        var packageResult = await env.Orchestrator.EvaluateAsync(new EvaluationRequest
        {
            TestItemId = "PILLING",
            StandardIds = new[] { "ISO-12945-2" },
            BuyerId = "BUYER-CAP",
            PackageSelections = new[] { new PackageSelectionInput("PKG-CAP", "L-CAP") },
            Inputs = new Dictionary<string, object?> { ["WashRequired"] = true }
        });

        Assert.True(
            packageResult.IsSuccess,
            packageResult.Error?.Message + " " + string.Join("; ", packageResult.Error?.Details ?? Array.Empty<string>()));
        var packageRun = packageResult.Value!;
        Assert.Equal(9L, Convert.ToInt64(packageRun.Parameters["WashCycles"]));
        var packageDecision = Assert.Single(packageRun.Plan!.CapabilityProviderDecisions);
        Assert.Equal("Standard:AATCC-135", packageDecision.SelectedProviderReference);
        Assert.Equal(HostCapabilitySelectionSources.BuyerPackageLine, packageDecision.SelectionSource);

        var explicitResult = await env.Orchestrator.EvaluateAsync(new EvaluationRequest
        {
            TestItemId = "PILLING",
            StandardIds = new[] { "ISO-12945-2" },
            BuyerId = "BUYER-CAP",
            PackageSelections = new[] { new PackageSelectionInput("PKG-CAP", "L-CAP") },
            Inputs = new Dictionary<string, object?> { ["WashRequired"] = true },
            CapabilitySelections = new[] { new CapabilitySelectionInput("PreWashProcedure", "Standard:ISO-6330") }
        });

        Assert.True(explicitResult.IsSuccess, explicitResult.Error?.Message);
        var explicitRun = explicitResult.Value!;
        Assert.Equal(5L, Convert.ToInt64(explicitRun.Parameters["WashCycles"]));
        Assert.Equal(
            HostCapabilitySelectionSources.ExplicitRequest,
            Assert.Single(explicitRun.Plan!.CapabilityProviderDecisions).SelectionSource);
    }

    [Fact]
    public async Task Orchestrator_BuyerManualControlOutputSelectsProviderAndFailsOnAmbiguityOrMissingProvider()
    {
        await using var env = TestEnvironment.Create();
        await env.SeedDefinitionsAsync();
        await env.SeedPillingItemAsync(requiredCapability: "PreWashProcedure");
        await env.SeedWashProvidersAsync();
        await env.SeedMainPillingStandardAsync(requireWashCycles: true);
        await env.SeedModeRequirementPolicyAsync();

        // 无任何显式/套餐/绑定/手工选择，且存在两个 Active 提供者：应暴露配置冲突。
        var ambiguous = await env.Orchestrator.EvaluateAsync(new EvaluationRequest
        {
            TestItemId = "PILLING",
            StandardIds = new[] { "ISO-12945-2" },
            Inputs = new Dictionary<string, object?> { ["WashRequired"] = true }
        });

        Assert.True(ambiguous.IsFailure);
        Assert.Equal(HostErrorCodes.ConfigurationConflict, ambiguous.Error!.Code);
        Assert.Contains(HostCapabilityProviderCodes.ProviderConflict, ambiguous.Error.Details);

        // Buyer manual RequirementPolicy 输出保留控制键 CapabilityProvider.PreWashProcedure。
        var buyer = Buyer.Create(BuyerId.Create("BUYER-MANUAL"), "Manual Buyer", status: ScopeStatus.Active);
        buyer.AddManualPolicy(
            "ManualWashProvider",
            BuyerManualPolicyType.RequirementPolicy,
            "Buyer:BUYER-MANUAL@1.0.0",
            targetScope: "PILLING",
            isEnabled: true);
        await env.Buyers.AddAsync(buyer);
        await env.AddPublicationAsync(
            RuleSetScopeType.Buyer,
            "BUYER-MANUAL",
            "1.0.0",
            RuleSetJson(
                "1.0.0",
                Rule(
                    "R-BUYER-PROVIDER",
                    10,
                    Comparison("WashRequired", "Equal", "true"),
                    ("CapabilityProvider.PreWashProcedure", "\"Standard:AATCC-135\""))));
        await env.Context.SaveChangesAsync();

        var manualResult = await env.Orchestrator.EvaluateAsync(new EvaluationRequest
        {
            TestItemId = "PILLING",
            StandardIds = new[] { "ISO-12945-2" },
            BuyerId = "BUYER-MANUAL",
            Inputs = new Dictionary<string, object?> { ["WashRequired"] = true }
        });

        Assert.True(
            manualResult.IsSuccess,
            manualResult.Error?.Message + " " + string.Join("; ", manualResult.Error?.Details ?? Array.Empty<string>()));
        var manualRun = manualResult.Value!;
        Assert.Equal(9L, Convert.ToInt64(manualRun.Parameters["WashCycles"]));
        var manualDecision = Assert.Single(manualRun.Plan!.CapabilityProviderDecisions);
        Assert.Equal("Standard:AATCC-135", manualDecision.SelectedProviderReference);
        Assert.Equal(HostCapabilitySelectionSources.BuyerManualControlOutput, manualDecision.SelectionSource);
        Assert.Equal(ValidationStatus.Valid, manualRun.Validation.Status);
        Assert.DoesNotContain(manualRun.Validation.ParameterValidations, item =>
            item.ParamName.StartsWith(HostCapabilityControlOutputs.ProviderPrefix, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Orchestrator_ProcedureProfileCanProvideCapabilityWhenExplicitlySelected()
    {
        await using var env = TestEnvironment.Create();
        await env.SeedDefinitionsAsync();
        await env.SeedPillingItemAsync(requiredCapability: "PreWashProcedure");
        await env.SeedWashProvidersAsync();
        await env.SeedMainPillingStandardAsync(requireWashCycles: true);
        await env.SeedModeRequirementPolicyAsync();

        var profile = ProcedureProfile.Create(
            ProcedureProfileId.Create("Miele-1"),
            "Miele washer profile",
            ruleSetRef: "ProcedureProfile:Miele-1@1.0.0",
            status: ScopeStatus.Active,
            providedCapabilities: new[] { "PreWashProcedure" });
        profile.SetContribution("WashCycles", isDefaultProducer: true, priority: 10);
        await env.ProcedureProfiles.AddAsync(profile);
        await env.AddPublicationAsync(
            RuleSetScopeType.ProcedureProfile,
            "Miele-1",
            "1.0.0",
            RuleSetJson(
                "1.0.0",
                Rule(
                    "R-MIELE",
                    10,
                    Comparison("WashRequired", "Equal", "true"),
                    ("WashCycles", "7"))));
        await env.Context.SaveChangesAsync();

        var result = await env.Orchestrator.EvaluateAsync(new EvaluationRequest
        {
            TestItemId = "PILLING",
            StandardIds = new[] { "ISO-12945-2" },
            Inputs = new Dictionary<string, object?> { ["WashRequired"] = true },
            CapabilitySelections = new[]
            {
                new CapabilitySelectionInput("PreWashProcedure", "ProcedureProfile:Miele-1")
            }
        });

        Assert.True(result.IsSuccess, result.Error?.Message + " " + string.Join("; ", result.Error?.Details ?? Array.Empty<string>()));
        var run = result.Value!;
        Assert.Equal(7L, Convert.ToInt64(run.Parameters["WashCycles"]));
        var decision = Assert.Single(run.Plan!.CapabilityProviderDecisions);
        Assert.Equal("ProcedureProfile:Miele-1", decision.SelectedProviderReference);
        Assert.Equal(CapabilityProviderKind.ProcedureProfile, decision.SelectedKind);
        Assert.Contains(run.Plan.Layers, layer =>
            layer.LayerKey == "ProcedureProfile:Miele-1" &&
            layer.ScopeType == RuleSetScopeType.ProcedureProfile);
    }

    [Fact]
    public async Task Orchestrator_FailsWhenRequiredCapabilityHasNoActiveProvider()
    {
        await using var env = TestEnvironment.Create();
        await env.SeedDefinitionsAsync();
        await env.SeedPillingItemAsync(requiredCapability: "PreWashProcedure");
        await env.SeedMainPillingStandardAsync(requireWashCycles: false);
        await env.SeedModeRequirementPolicyAsync();

        var missing = await env.Orchestrator.EvaluateAsync(new EvaluationRequest
        {
            TestItemId = "PILLING",
            StandardIds = new[] { "ISO-12945-2" },
            Inputs = new Dictionary<string, object?> { ["WashRequired"] = true }
        });

        Assert.True(missing.IsFailure);
        Assert.Equal(HostErrorCodes.MissingProducer, missing.Error!.Code);
        Assert.Contains(HostCapabilityProviderCodes.ProviderMissing, missing.Error.Details);

        // 仅存在非 Active 提供者时仍视为无可用提供者，并保留 inactive 原因。
        var inactive = Standard.Create(
            StandardId.Create("DRAFT-WASH"),
            "Draft Wash",
            ruleSetRef: "Standard:DRAFT-WASH@1.0.0",
            status: ScopeStatus.Draft,
            providedCapabilities: new[] { "PreWashProcedure" });
        await env.Standards.AddAsync(inactive);
        await env.Context.SaveChangesAsync();

        var inactiveResult = await env.Orchestrator.EvaluateAsync(new EvaluationRequest
        {
            TestItemId = "PILLING",
            StandardIds = new[] { "ISO-12945-2" },
            Inputs = new Dictionary<string, object?> { ["WashRequired"] = true }
        });

        Assert.True(inactiveResult.IsFailure);
        Assert.Equal(HostErrorCodes.MissingProducer, inactiveResult.Error!.Code);
        Assert.Contains(inactiveResult.Error.Details, detail =>
            detail.StartsWith("Standard:DRAFT-WASH:", StringComparison.OrdinalIgnoreCase) &&
            detail.Contains(HostCapabilityProviderCodes.ProviderInactive, StringComparison.Ordinal));
    }

    [Fact]
    public async Task SealedContribution_BlocksLaterBuyerManualOverwrite()
    {
        await using var env = TestEnvironment.Create();
        await env.SeedDefinitionsAsync();
        await env.SeedPillingItemAsync(requiredCapability: "PreWashProcedure");
        await env.SeedWashProvidersAsync();
        await env.SeedMainPillingStandardAsync(requireWashCycles: true);
        await env.SeedModeRequirementPolicyAsync();

        var buyer = Buyer.Create(BuyerId.Create("BUYER-SEAL"), "Sealed Buyer", status: ScopeStatus.Active);
        buyer.AddManualPolicy(
            "BuyerPillingOverride",
            BuyerManualPolicyType.OverrideRuleSet,
            "Buyer:BUYER-SEAL@1.0.0",
            targetScope: "PILLING",
            targetParameters: new[] { "PillingGrade" },
            isEnabled: true);
        await env.Buyers.AddAsync(buyer);
        await env.AddPublicationAsync(
            RuleSetScopeType.Buyer,
            "BUYER-SEAL",
            "1.0.0",
            RuleSetJson(
                "1.0.0",
                Rule(
                    "R-BUYER-PILLING",
                    10,
                    Comparison("WashRequired", "Equal", "true"),
                    ("PillingGrade", "\"BuyerOverride\""))));
        await env.Context.SaveChangesAsync();

        var result = await env.Orchestrator.EvaluateAsync(new EvaluationRequest
        {
            TestItemId = "PILLING",
            StandardIds = new[] { "ISO-12945-2" },
            BuyerId = "BUYER-SEAL",
            Inputs = new Dictionary<string, object?> { ["WashRequired"] = true },
            CapabilitySelections = new[] { new CapabilitySelectionInput("PreWashProcedure", "Standard:ISO-6330") }
        });

        Assert.True(result.IsSuccess, result.Error?.Message + " " + string.Join("; ", result.Error?.Details ?? Array.Empty<string>()));
        var run = result.Value!;
        Assert.Equal("Washed4", run.Parameters["PillingGrade"]);
        Assert.Equal(ValidationStatus.Valid, run.Validation.Status);
        var selected = run.ParameterResolutions
            .Last(resolution =>
                resolution.IsSelected &&
                resolution.ParamName == "PillingGrade");
        Assert.Equal("Standard:ISO-12945-2", selected.SourceLayerKey);
        Assert.True(selected.IsSealed);
    }

    [Fact]
    public async Task SealedContribution_WithDifferentRequestInput_NeedsManualReviewAndKeepsSealedValue()
    {
        await using var env = TestEnvironment.Create();
        await env.SeedDefinitionsAsync();
        await env.SeedPillingItemAsync(requiredCapability: "PreWashProcedure");
        await env.SeedWashProvidersAsync();
        await env.SeedMainPillingStandardAsync(requireWashCycles: true);
        await env.SeedModeRequirementPolicyAsync();

        var result = await env.Orchestrator.EvaluateAsync(new EvaluationRequest
        {
            TestItemId = "PILLING",
            StandardIds = new[] { "ISO-12945-2" },
            Inputs = new Dictionary<string, object?>
            {
                ["WashRequired"] = true,
                ["PillingGrade"] = "External3"
            },
            CapabilitySelections = new[] { new CapabilitySelectionInput("PreWashProcedure", "Standard:ISO-6330") }
        });

        Assert.True(result.IsSuccess, result.Error?.Message + " " + string.Join("; ", result.Error?.Details ?? Array.Empty<string>()));
        var run = result.Value!;
        Assert.Equal("Washed4", run.Parameters["PillingGrade"]);
        Assert.Equal(ValidationStatus.NeedsManualReview, run.Validation.Status);
        var conflict = Assert.Single(run.Validation.SourceConflicts);
        Assert.Equal(HostParameterSourceConflictCodes.SealedInputConflict, conflict.ReasonCode);
        Assert.Equal("PillingGrade", conflict.ParamName);
        Assert.Equal("RequestInput", conflict.ConflictingSourceLayerKey);
    }

    [Fact]
    public async Task MultipleSealedSourcesAtSamePriority_ConflictNeedsManualReview()
    {
        await using var env = TestEnvironment.Create();
        await env.SeedDefinitionsAsync();
        await env.SeedPillingItemAsync(requiredCapability: "PreWashProcedure");
        await env.SeedWashProvidersAsync();
        await env.SeedMainPillingStandardAsync(requireWashCycles: true);
        await env.SeedModeRequirementPolicyAsync();

        var second = Standard.Create(
            StandardId.Create("ISO-9999"),
            "Second sealed pilling method",
            ruleSetRef: "Standard:ISO-9999@1.0.0",
            status: ScopeStatus.Active);
        second.SetContribution("PillingGrade", isDefaultProducer: false, priority: 20, isSealed: true);
        await env.Standards.AddAsync(second);
        await env.AddPublicationAsync(
            RuleSetScopeType.Standard,
            "ISO-9999",
            "1.0.0",
            RuleSetJson(
                "1.0.0",
                Rule(
                    "R-SECOND-PILLING",
                    10,
                    Comparison("WashCycles", "GreaterThanOrEqual", "5"),
                    ("PillingGrade", "\"Grade3\""))));
        await env.Context.SaveChangesAsync();

        var result = await env.Orchestrator.EvaluateAsync(new EvaluationRequest
        {
            TestItemId = "PILLING",
            StandardIds = new[] { "ISO-12945-2", "ISO-9999" },
            Inputs = new Dictionary<string, object?> { ["WashRequired"] = true },
            CapabilitySelections = new[] { new CapabilitySelectionInput("PreWashProcedure", "Standard:ISO-6330") }
        });

        Assert.True(result.IsSuccess, result.Error?.Message + " " + string.Join("; ", result.Error?.Details ?? Array.Empty<string>()));
        var run = result.Value!;
        Assert.Equal(ValidationStatus.NeedsManualReview, run.Validation.Status);
        var conflict = Assert.Single(run.Validation.SourceConflicts);
        Assert.Equal(HostParameterSourceConflictCodes.SealedSamePriorityConflict, conflict.ReasonCode);
        Assert.Equal("PillingGrade", conflict.ParamName);
        Assert.Equal("Grade3", run.Parameters["PillingGrade"]);
    }

    [Fact]
    public async Task RequirementSealed_BlocksInputConflictEvenWhenContributionIsNotSealed()
    {
        await using var env = TestEnvironment.Create();
        await env.SeedDefinitionsAsync();
        await env.SeedPillingItemAsync(requiredCapability: "PreWashProcedure", sealPillingGrade: true);
        await env.SeedWashProvidersAsync();
        await env.SeedMainPillingStandardAsync(requireWashCycles: true, sealPillingGrade: false);
        await env.SeedModeRequirementPolicyAsync();

        var result = await env.Orchestrator.EvaluateAsync(new EvaluationRequest
        {
            TestItemId = "PILLING",
            StandardIds = new[] { "ISO-12945-2" },
            Inputs = new Dictionary<string, object?>
            {
                ["WashRequired"] = true,
                ["PillingGrade"] = "External3"
            },
            CapabilitySelections = new[] { new CapabilitySelectionInput("PreWashProcedure", "Standard:ISO-6330") }
        });

        Assert.True(result.IsSuccess, result.Error?.Message + " " + string.Join("; ", result.Error?.Details ?? Array.Empty<string>()));
        var run = result.Value!;
        Assert.Equal("Washed4", run.Parameters["PillingGrade"]);
        Assert.Equal(ValidationStatus.NeedsManualReview, run.Validation.Status);
        Assert.Contains(run.Validation.SourceConflicts, conflict =>
            conflict.ParamName == "PillingGrade" &&
            conflict.ReasonCode == HostParameterSourceConflictCodes.SealedInputConflict);
        Assert.True(run.ParameterResolutions.Last(resolution =>
            resolution.IsSelected && resolution.ParamName == "PillingGrade").IsSealed);
    }

    [Fact]
    public async Task RequirementSourcePrecedence_OverridesDefaultSourceOrder()
    {
        await using var env = TestEnvironment.Create();
        await env.SeedDefinitionsAsync();
        await env.SeedPillingItemAsync(
            requiredCapability: "PreWashProcedure",
            washCyclesPrecedence: new[]
            {
                ParameterSourceKind.StandardRule,
                ParameterSourceKind.BuyerManualOverride
            });
        await env.SeedWashProvidersAsync();
        await env.SeedMainPillingStandardAsync(requireWashCycles: true);
        await env.SeedModeRequirementPolicyAsync();

        var buyer = Buyer.Create(BuyerId.Create("BUYER-PRECEDENCE"), "Precedence Buyer", status: ScopeStatus.Active);
        buyer.AddManualPolicy(
            "BuyerWashOverride",
            BuyerManualPolicyType.OverrideRuleSet,
            "Buyer:BUYER-PRECEDENCE@1.0.0",
            targetScope: "PILLING",
            targetParameters: new[] { "WashCycles" },
            isEnabled: true);
        await env.Buyers.AddAsync(buyer);
        await env.AddPublicationAsync(
            RuleSetScopeType.Buyer,
            "BUYER-PRECEDENCE",
            "1.0.0",
            RuleSetJson(
                "1.0.0",
                Rule(
                    "R-BUYER-WASH",
                    10,
                    Comparison("WashRequired", "Equal", "true"),
                    ("WashCycles", "3"))));
        await env.Context.SaveChangesAsync();

        var result = await env.Orchestrator.EvaluateAsync(new EvaluationRequest
        {
            TestItemId = "PILLING",
            StandardIds = new[] { "ISO-12945-2" },
            BuyerId = "BUYER-PRECEDENCE",
            Inputs = new Dictionary<string, object?> { ["WashRequired"] = true },
            CapabilitySelections = new[] { new CapabilitySelectionInput("PreWashProcedure", "Standard:ISO-6330") }
        });

        Assert.True(result.IsSuccess, result.Error?.Message + " " + string.Join("; ", result.Error?.Details ?? Array.Empty<string>()));
        var run = result.Value!;
        Assert.Equal(5L, Convert.ToInt64(run.Parameters["WashCycles"]));
        Assert.Equal(ValidationStatus.Valid, run.Validation.Status);
        Assert.Equal("Standard:ISO-6330", run.ParameterResolutions.Last(resolution =>
            resolution.IsSelected && resolution.ParamName == "WashCycles").SourceLayerKey);
    }

    [Fact]
    public async Task HigherScopeSourcePriority_SealedProviderWinsWithoutConflict()
    {
        await using var env = TestEnvironment.Create();
        await env.SeedDefinitionsAsync();
        await env.SeedPillingItemAsync(requiredCapability: "PreWashProcedure");
        await env.SeedWashProvidersAsync();
        await env.SeedMainPillingStandardAsync(requireWashCycles: true);
        await env.SeedModeRequirementPolicyAsync();

        var second = Standard.Create(
            StandardId.Create("ISO-9999"),
            "Second sealed pilling method",
            ruleSetRef: "Standard:ISO-9999@1.0.0",
            status: ScopeStatus.Active,
            sourcePriority: 900);
        second.SetContribution("PillingGrade", isDefaultProducer: false, priority: 20, isSealed: true);
        await env.Standards.AddAsync(second);
        await env.AddPublicationAsync(
            RuleSetScopeType.Standard,
            "ISO-9999",
            "1.0.0",
            RuleSetJson(
                "1.0.0",
                Rule(
                    "R-SECOND-PILLING",
                    10,
                    Comparison("WashCycles", "GreaterThanOrEqual", "5"),
                    ("PillingGrade", "\"Grade3\""))));
        await env.Context.SaveChangesAsync();

        var result = await env.Orchestrator.EvaluateAsync(new EvaluationRequest
        {
            TestItemId = "PILLING",
            StandardIds = new[] { "ISO-12945-2", "ISO-9999" },
            Inputs = new Dictionary<string, object?> { ["WashRequired"] = true },
            CapabilitySelections = new[] { new CapabilitySelectionInput("PreWashProcedure", "Standard:ISO-6330") }
        });

        Assert.True(
            result.IsSuccess,
            result.Error?.Message + " " + string.Join("; ", result.Error?.Details ?? Array.Empty<string>()));
        var run = result.Value!;
        Assert.Equal("Grade3", run.Parameters["PillingGrade"]);
        Assert.Equal(ValidationStatus.Valid, run.Validation.Status);
        Assert.Empty(run.Validation.SourceConflicts);
        var selected = run.ParameterResolutions.Last(resolution =>
            resolution.IsSelected && resolution.ParamName == "PillingGrade");
        Assert.Equal("Standard:ISO-9999", selected.SourceLayerKey);
        Assert.Equal(900, selected.SourcePriority);
    }

    [Fact]
    public async Task RequirementMarkedNotEligibleAsCondition_IsFilteredFromGeneratedAndInputConditions()
    {
        await using var env = TestEnvironment.Create();
        await env.SeedDefinitionsAsync();
        await env.SeedPillingItemAsync(
            requiredCapability: "PreWashProcedure",
            pillingGradeEligibleAsCondition: false);
        await env.SeedWashProvidersAsync();
        await env.SeedMainPillingStandardAsync(requireWashCycles: true, sealPillingGrade: false);
        await env.SeedModeRequirementPolicyAsync();
        await env.SeedConditionObserverStandardAsync();

        var result = await env.Orchestrator.EvaluateAsync(new EvaluationRequest
        {
            TestItemId = "PILLING",
            StandardIds = new[] { "ISO-12945-2", "ISO-OBSERVER" },
            Inputs = new Dictionary<string, object?>
            {
                ["WashRequired"] = true,
                // 即使 Inputs 提供同名值，也应因需求级不可回流而被过滤出规则条件。
                ["PillingGrade"] = "Washed4"
            },
            CapabilitySelections = new[] { new CapabilitySelectionInput("PreWashProcedure", "Standard:ISO-6330") }
        });

        Assert.True(result.IsSuccess, result.Error?.Message + " " + string.Join("; ", result.Error?.Details ?? Array.Empty<string>()));
        var run = result.Value!;
        Assert.Equal("Washed4", run.Parameters["PillingGrade"]);
        Assert.False(run.Parameters.ContainsKey("SawGrade"));
        Assert.Contains("PillingGrade", run.Plan!.HiddenConditionParameters);
        Assert.Equal(ValidationStatus.Valid, run.Validation.Status);
        var resolution = run.ParameterResolutions.Last(item =>
            item.IsSelected && item.ParamName == "PillingGrade");
        Assert.False(resolution.IsEligibleAsCondition);
    }

    [Fact]
    public async Task ContributionMarkedNotEligibleAsCondition_IsHiddenButStillInResultAndValidation()
    {
        await using var env = TestEnvironment.Create();
        await env.SeedDefinitionsAsync();
        await env.SeedPillingItemAsync(requiredCapability: "PreWashProcedure");
        await env.SeedWashProvidersAsync();
        await env.SeedMainPillingStandardAsync(
            requireWashCycles: true,
            sealPillingGrade: false,
            pillingGradeEligibleAsCondition: false);
        await env.SeedModeRequirementPolicyAsync();
        await env.SeedConditionObserverStandardAsync();

        var result = await env.Orchestrator.EvaluateAsync(new EvaluationRequest
        {
            TestItemId = "PILLING",
            StandardIds = new[] { "ISO-12945-2", "ISO-OBSERVER" },
            Inputs = new Dictionary<string, object?> { ["WashRequired"] = true },
            CapabilitySelections = new[] { new CapabilitySelectionInput("PreWashProcedure", "Standard:ISO-6330") }
        });

        Assert.True(result.IsSuccess, result.Error?.Message + " " + string.Join("; ", result.Error?.Details ?? Array.Empty<string>()));
        var run = result.Value!;
        Assert.Equal("Washed4", run.Parameters["PillingGrade"]);
        Assert.False(run.Parameters.ContainsKey("SawGrade"));
        Assert.Contains("PillingGrade", run.Plan!.HiddenConditionParameters);
        Assert.Equal(ValidationStatus.Valid, run.Validation.Status);
        Assert.Contains(run.Validation.ParameterValidations, validation =>
            validation.ParamName == "PillingGrade" &&
            validation.Status == ParameterValidationStatus.Valid);
        var resolution = run.ParameterResolutions.Last(item =>
            item.IsSelected && item.ParamName == "PillingGrade");
        Assert.False(resolution.IsEligibleAsCondition);
    }

    [Fact]
    public async Task HiddenProviderRequiredInput_ReturnsConfigurationConflict()
    {
        await using var env = TestEnvironment.Create();
        await env.SeedDefinitionsAsync();
        await env.SeedPillingItemAsync(requiredCapability: "PreWashProcedure");
        await env.SeedWashProvidersAsync(isoWashEligibleAsCondition: false);
        await env.SeedMainPillingStandardAsync(requireWashCycles: true);
        await env.SeedModeRequirementPolicyAsync();

        var result = await env.Orchestrator.EvaluateAsync(new EvaluationRequest
        {
            TestItemId = "PILLING",
            StandardIds = new[] { "ISO-12945-2" },
            Inputs = new Dictionary<string, object?> { ["WashRequired"] = true },
            CapabilitySelections = new[] { new CapabilitySelectionInput("PreWashProcedure", "Standard:ISO-6330") }
        });

        Assert.True(result.IsFailure);
        Assert.Equal(HostErrorCodes.ConfigurationConflict, result.Error!.Code);
        Assert.Contains(result.Error.Details, detail =>
            detail.Contains(HostConditionVisibilityCodes.NotEligibleAsCondition, StringComparison.Ordinal) &&
            detail.Contains("WashCycles", StringComparison.OrdinalIgnoreCase));
    }

    private sealed class TestEnvironment : IAsyncDisposable
    {
        private TestEnvironment(
            HostDbContext context,
            MutableClock clock,
            TestItemRepository testItems,
            StandardRepository standards,
            StandardFamilyRepository families,
            ProcedureProfileRepository procedureProfiles,
            BuyerRepository buyers,
            RuleSetPublicationRepository publications,
            TestItemStandardBindingRepository bindings,
            RequirementPolicyRepository requirementPolicies,
            ApplicabilityPolicyRepository applicabilityPolicies,
            ParamDefinitionRepository paramDefinitions,
            EvaluationOrchestrator orchestrator)
        {
            Context = context;
            Clock = clock;
            TestItems = testItems;
            Standards = standards;
            Families = families;
            ProcedureProfiles = procedureProfiles;
            Buyers = buyers;
            Publications = publications;
            Bindings = bindings;
            RequirementPolicies = requirementPolicies;
            ApplicabilityPolicies = applicabilityPolicies;
            ParamDefinitions = paramDefinitions;
            Orchestrator = orchestrator;
        }

        public HostDbContext Context { get; }
        public MutableClock Clock { get; }
        public TestItemRepository TestItems { get; }
        public StandardRepository Standards { get; }
        public StandardFamilyRepository Families { get; }
        public ProcedureProfileRepository ProcedureProfiles { get; }
        public BuyerRepository Buyers { get; }
        public RuleSetPublicationRepository Publications { get; }
        public TestItemStandardBindingRepository Bindings { get; }
        public RequirementPolicyRepository RequirementPolicies { get; }
        public ApplicabilityPolicyRepository ApplicabilityPolicies { get; }
        public ParamDefinitionRepository ParamDefinitions { get; }
        public EvaluationOrchestrator Orchestrator { get; }

        public static TestEnvironment Create()
        {
            var options = new DbContextOptionsBuilder<HostDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
                .Options;
            var clock = new MutableClock(new DateTime(2026, 12, 25, 8, 0, 0, DateTimeKind.Utc));
            var context = new HostDbContext(options, clock);
            var testItems = new TestItemRepository(context);
            var standards = new StandardRepository(context);
            var families = new StandardFamilyRepository(context);
            var procedureProfiles = new ProcedureProfileRepository(context);
            var buyers = new BuyerRepository(context);
            var publications = new RuleSetPublicationRepository(context);
            var bindings = new TestItemStandardBindingRepository(context);
            var requirementPolicies = new RequirementPolicyRepository(context);
            var applicabilityPolicies = new ApplicabilityPolicyRepository(context);
            var paramDefinitions = new ParamDefinitionRepository(context);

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

            return new TestEnvironment(
                context,
                clock,
                testItems,
                standards,
                families,
                procedureProfiles,
                buyers,
                publications,
                bindings,
                requirementPolicies,
                applicabilityPolicies,
                paramDefinitions,
                orchestrator);
        }

        public async Task SeedDefinitionsAsync()
        {
            await AddDefinitionAsync("Mode", ParamValueType.String);
            await AddDefinitionAsync("WashCycles", ParamValueType.Number);
            await AddDefinitionAsync("PillingGrade", ParamValueType.String);
            await Context.SaveChangesAsync();
        }

        private async Task AddDefinitionAsync(string name, ParamValueType type)
        {
            var definition = ParamDefinition.Create(ParamDefinitionId.Create(name), type);
            definition.Activate();
            await ParamDefinitions.AddAsync(definition);
        }

        public async Task SeedPillingItemAsync(
            string requiredCapability,
            bool sealPillingGrade = false,
            IReadOnlyList<ParameterSourceKind>? washCyclesPrecedence = null,
            bool pillingGradeEligibleAsCondition = true)
        {
            var item = TestItem.Create(
                TestItemId.Create("PILLING"),
                "Pilling Resistance",
                "抗起球",
                null,
                TestGroup.Physics,
                status: TestItemStatus.Active);
            item.AddRequirementGroup("Base");
            item.AddRequirement(
                "Base",
                "PillingGrade",
                isSealed: sealPillingGrade,
                isEligibleAsCondition: pillingGradeEligibleAsCondition);
            item.AddRequirementGroup(
                "Washed",
                "洗后样",
                RequirementGroupRole.Preparation,
                Comparison("Mode", "Equal", "\"Washed-Sample Mode\""),
                new[] { requiredCapability });
            item.AddRequirement("Washed", "WashCycles", sourcePrecedence: washCyclesPrecedence);
            await TestItems.AddAsync(item);
            await Context.SaveChangesAsync();
        }

        public async Task SeedWashProvidersAsync(bool isoWashEligibleAsCondition = true)
        {
            var iso = Standard.Create(
                StandardId.Create("ISO-6330"),
                "ISO 6330 Washing",
                ruleSetRef: "Standard:ISO-6330@1.0.0",
                status: ScopeStatus.Active,
                providedCapabilities: new[] { "PreWashProcedure" });
            iso.SetContribution(
                "WashCycles",
                isDefaultProducer: true,
                priority: 10,
                isEligibleAsCondition: isoWashEligibleAsCondition);

            var aatcc = Standard.Create(
                StandardId.Create("AATCC-135"),
                "AATCC 135 Washing",
                ruleSetRef: "Standard:AATCC-135@1.0.0",
                status: ScopeStatus.Active,
                providedCapabilities: new[] { "PreWashProcedure" });
            aatcc.SetContribution("WashCycles", isDefaultProducer: true, priority: 10);

            await Standards.AddAsync(iso);
            await Standards.AddAsync(aatcc);
            await AddPublicationAsync(
                RuleSetScopeType.Standard,
                "ISO-6330",
                "1.0.0",
                RuleSetJson(
                    "1.0.0",
                    Rule(
                        "R-ISO-WASH",
                        10,
                        Comparison("Mode", "Equal", "\"Washed-Sample Mode\""),
                        ("WashCycles", "5"))));
            await AddPublicationAsync(
                RuleSetScopeType.Standard,
                "AATCC-135",
                "1.0.0",
                RuleSetJson(
                    "1.0.0",
                    Rule(
                        "R-AATCC-WASH",
                        10,
                        Comparison("Mode", "Equal", "\"Washed-Sample Mode\""),
                        ("WashCycles", "9"))));
            await Context.SaveChangesAsync();
        }

        public async Task SeedMainPillingStandardAsync(
            bool requireWashCycles,
            bool sealPillingGrade = true,
            bool pillingGradeEligibleAsCondition = true)
        {
            var main = Standard.Create(
                StandardId.Create("ISO-12945-2"),
                "ISO 12945-2 Pilling",
                ruleSetRef: "Standard:ISO-12945-2@1.0.0",
                status: ScopeStatus.Active);
            main.SetContribution(
                "PillingGrade",
                isDefaultProducer: true,
                priority: 10,
                requiredInputs: requireWashCycles ? new[] { "WashCycles" } : null,
                isSealed: sealPillingGrade,
                isEligibleAsCondition: pillingGradeEligibleAsCondition);
            await Standards.AddAsync(main);
            await AddPublicationAsync(
                RuleSetScopeType.Standard,
                "ISO-12945-2",
                "1.0.0",
                requireWashCycles
                    ? RuleSetJson(
                        "1.0.0",
                        Rule(
                            "R-PILLING-WASHED",
                            10,
                            Comparison("WashCycles", "GreaterThanOrEqual", "5"),
                            ("PillingGrade", "\"Washed4\"")))
                    : RuleSetJson(
                        "1.0.0",
                        Rule(
                            "R-PILLING-ORIGINAL",
                            10,
                            Comparison("WashRequired", "Equal", "false"),
                            ("PillingGrade", "\"Original4\""))));
            await Context.SaveChangesAsync();
        }

        public async Task SeedConditionObserverStandardAsync()
        {
            var observer = Standard.Create(
                StandardId.Create("ISO-OBSERVER"),
                "Condition visibility observer",
                ruleSetRef: "Standard:ISO-OBSERVER@1.0.0",
                status: ScopeStatus.Active);
            observer.SetContribution("SawGrade", isDefaultProducer: false, priority: 10);
            await Standards.AddAsync(observer);
            await AddPublicationAsync(
                RuleSetScopeType.Standard,
                "ISO-OBSERVER",
                "1.0.0",
                RuleSetJson(
                    "1.0.0",
                    Rule(
                        "R-OBSERVER",
                        10,
                        Comparison("PillingGrade", "Equal", "\"Washed4\""),
                        ("SawGrade", "\"visible\""))));
            await Context.SaveChangesAsync();
        }

        public async Task SeedModeRequirementPolicyAsync()
        {
            var publication = await AddPublicationAsync(
                RuleSetScopeType.TestItem,
                "PILLING",
                "1.0.0",
                RuleSetJson(
                    "1.0.0",
                    Rule(
                        "R-MODE",
                        10,
                        Comparison("WashRequired", "Equal", "true"),
                        ("Mode", "\"Washed-Sample Mode\""))));
            var policy = RequirementPolicy.Create(
                "PillingModeControl",
                RuleSetScopeType.TestItem,
                "PILLING",
                publication.Id,
                isEnabled: true);
            policy.ChangeStatus(ScopeStatus.Active);
            await RequirementPolicies.AddAsync(policy);
            await Context.SaveChangesAsync();
        }

        public async Task<RuleSetPublication> AddPublicationAsync(
            RuleSetScopeType scopeType,
            string? scopeKey,
            string version,
            string json)
        {
            var publication = RuleSetPublication.Create(scopeType, scopeKey, version, "1.0", json);
            publication.Publish(Clock.UtcNow, "test");
            publication.Activate(Clock.UtcNow, "test");
            await Publications.AddAsync(publication);
            await Context.SaveChangesAsync();
            return publication;
        }

        public ValueTask DisposeAsync() => Context.DisposeAsync();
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

    private sealed class MutableClock : IClock
    {
        public MutableClock(DateTime utcNow) => UtcNow = utcNow;
        public DateTime UtcNow { get; set; }
    }
}
