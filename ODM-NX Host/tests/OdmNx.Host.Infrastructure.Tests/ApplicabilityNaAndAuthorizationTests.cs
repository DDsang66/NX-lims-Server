using Microsoft.EntityFrameworkCore;
using OdmNx.Host.Application.Contracts;
using OdmNx.Host.Application.Exchange;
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
using OdmNx.ParamEngine.Core.Expressions;
using Xunit;

namespace OdmNx.Host.Infrastructure.Tests;

/// <summary>
/// P8-12：适用性覆盖授权端口、审计字段、N/A 输出统一，以及
/// BuyerPackageItem / TestItemStandardBinding 策略作用域。
/// </summary>
public sealed class ApplicabilityNaAndAuthorizationTests
{
    [Fact]
    public async Task Orchestrator_AppliesNaPoliciesFromBuyerPackageItemAndBindingScopes()
    {
        var env = await TestEnvironment.CreateAsync();
        await using var _ = env;

        var testItem = TestItem.Create(
            TestItemId.Create("PFO_008"),
            "Pilling Resistance",
            "织物起球",
            null,
            TestGroup.Physics,
            status: TestItemStatus.Active);
        testItem.AddRequirementGroup("Base");
        testItem.AddRequirement("Base", "PkgParam");
        await env.TestItems.AddAsync(testItem);

        var standard = Standard.Create(
            StandardId.Create("ISO-12945-1"),
            "Pilling method",
            status: ScopeStatus.Active);
        await env.Standards.AddAsync(standard);

        var binding = TestItemStandardBinding.Create(
            TestItemId.Create("PFO_008"),
            StandardId.Create("ISO-12945-1"),
            null,
            status: ScopeStatus.Active);
        binding.SetRequirement("BindParam", true, RequirementMissingPolicy.RequireInput);
        await env.Bindings.AddAsync(binding);

        var buyer = Buyer.Create(BuyerId.Create("BUYER-1"), "Buyer", status: ScopeStatus.Active);
        buyer.AddPackage(BuyerPackageId.Create("PKG-1"), "Package", "P", "1.0", ScopeStatus.Active);
        buyer.AddPackageLine(
            BuyerPackageId.Create("PKG-1"),
            BuyerPackageLineId.Create("L-1"),
            testItemId: TestItemId.Create("PFO_008"),
            priority: 10);
        await env.Buyers.AddAsync(buyer);

        var packageNaPolicy = ApplicabilityPolicy.Create(
            "PackageParamNa",
            RuleSetScopeType.BuyerPackageItem,
            "PKG-1:L-1",
            ApplicabilityTargetType.Parameter,
            "PkgParam",
            Comparison("Feature", "Equal", "true"),
            ApplicabilityOutcome.NotApplicable,
            "PACKAGE_PARAM_NA",
            "Parameter excluded by package policy.",
            "1.0");
        packageNaPolicy.ChangeStatus(ScopeStatus.Active);
        await env.ApplicabilityPolicies.AddAsync(packageNaPolicy);

        var bindingNaPolicy = ApplicabilityPolicy.Create(
            "BindingParamNa",
            RuleSetScopeType.TestItemStandardBinding,
            "PFO_008:ISO-12945-1",
            ApplicabilityTargetType.Parameter,
            "BindParam",
            Comparison("Feature", "Equal", "true"),
            ApplicabilityOutcome.NotApplicable,
            "BINDING_PARAM_NA",
            "Parameter excluded by binding policy.",
            "1.0");
        bindingNaPolicy.ChangeStatus(ScopeStatus.Active);
        await env.ApplicabilityPolicies.AddAsync(bindingNaPolicy);
        await env.Context.SaveChangesAsync();

        var orchestrator = env.CreateOrchestrator();
        var result = await orchestrator.EvaluateAsync(new EvaluationRequest
        {
            TestItemId = "PFO_008",
            StandardIds = new[] { "ISO-12945-1" },
            BuyerId = "BUYER-1",
            PackageSelections = new[] { new PackageSelectionInput("PKG-1", "L-1") },
            Inputs = new Dictionary<string, object?> { ["Feature"] = true }
        });

        Assert.True(result.IsSuccess, result.Error?.Message);
        var run = result.Value!;
        Assert.Equal(EvaluationOutcome.Completed, run.Outcome);
        Assert.Equal(ValidationStatus.Valid, run.Validation.Status);
        Assert.False(run.Validation.RequiresManualReview);

        Assert.Equal("N/A", run.Parameters["PkgParam"]);
        Assert.Equal("N/A", run.Parameters["BindParam"]);
        Assert.Equal(2, run.Plan!.Requirements.Count);
        Assert.All(run.Plan.Requirements, item => Assert.True(item.IsNotApplicable));
        Assert.Equal(2, run.Validation.Items.Count);
        Assert.All(run.Validation.Items, item =>
        {
            Assert.Equal(RequirementValidationStatus.NotApplicable, item.Status);
            Assert.Equal("N/A", item.Value);
        });

        Assert.Contains(run.ApplicabilityDecisions, decision =>
            decision.TargetType == ApplicabilityTargetType.Parameter &&
            decision.TargetKey == "PkgParam" &&
            decision.Outcome == ApplicabilityDecisionOutcome.NotApplicable &&
            decision.SourceScopeType == RuleSetScopeType.BuyerPackageItem &&
            decision.SourceScopeKey == "PKG-1:L-1");
        Assert.Contains(run.ApplicabilityDecisions, decision =>
            decision.TargetType == ApplicabilityTargetType.Parameter &&
            decision.TargetKey == "BindParam" &&
            decision.Outcome == ApplicabilityDecisionOutcome.NotApplicable &&
            decision.SourceScopeType == RuleSetScopeType.TestItemStandardBinding &&
            decision.SourceScopeKey == "PFO_008:ISO-12945-1");
    }

    [Fact]
    public async Task Orchestrator_UsesAuthorizationPortAndProjectsAuditFields()
    {
        var env = await TestEnvironment.CreateAsync();
        await using var _ = env;
        await SeedAuthTestItemAsync(env);

        var authorizedAt = new DateTime(2026, 12, 25, 9, 30, 0, DateTimeKind.Utc);
        var authorizer = new DelegateAuthorizer(_ => Result<ApplicabilityOverrideAuthorization>.Ok(
            new ApplicabilityOverrideAuthorization(
                true,
                AuthorizationReference: "AUTH-PORT-9",
                AuthorizedBy: "qa.lead",
                AuthorizationMethod: "AuthorizationPort",
                AuthorizedAtUtc: authorizedAt)));

        var orchestrator = env.CreateOrchestrator(authorizer);
        var result = await orchestrator.EvaluateAsync(new EvaluationRequest
        {
            TestItemId = "ITEM-AUTH",
            Inputs = new Dictionary<string, object?> { ["Feature"] = true },
            ApplicabilityOverrides = new[]
            {
                new ApplicabilityOverrideDirective(
                    ApplicabilityTargetType.Parameter,
                    "ParamA",
                    ForceApplicable: true,
                    ReasonCode: "ORDER_FORCE",
                    ReasonText: "Order requires test.",
                    AuthorizationReference: "REQ-1",
                    IsAuthorized: false)
            }
        });

        Assert.True(result.IsSuccess, result.Error?.Message);
        var run = result.Value!;
        Assert.Equal(1, authorizer.Calls);
        Assert.Equal(EvaluationOutcome.ForcedCompleted, run.Outcome);
        var decision = Assert.Single(
            run.ApplicabilityDecisions,
            item => item.TargetType == ApplicabilityTargetType.Parameter && item.TargetKey == "ParamA");
        Assert.Equal(ApplicabilityDecisionOutcome.ForcedApplicable, decision.Outcome);
        Assert.NotNull(decision.OverriddenDecision);
        Assert.Equal(ApplicabilityDecisionOutcome.NotApplicable, decision.OverriddenDecision!.Outcome);
        Assert.Equal("AUTH-PORT-9", decision.AuthorizationReference);
        Assert.Equal("qa.lead", decision.AuthorizedBy);
        Assert.Equal("AuthorizationPort", decision.AuthorizationMethod);
        Assert.Equal(authorizedAt, decision.AuthorizedAtUtc);

        var json = EvaluationExchangeJson.SerializeSuccess(run);
        Assert.Contains("\"authorizedBy\":\"qa.lead\"", json);
        Assert.Contains("\"authorizationMethod\":\"AuthorizationPort\"", json);
        Assert.Contains("\"authorizedAtUtc\":\"2026-12-25T09:30:00Z\"", json);

        var parsed = EvaluationExchangeJson.DeserializeSuccess(json);
        Assert.True(parsed.IsSuccess, parsed.Error?.Message);
        var projected = Assert.Single(
            parsed.Value!.ApplicabilityDecisions,
            item => item.TargetType == ApplicabilityTargetType.Parameter && item.TargetKey == "ParamA");
        Assert.Equal("AUTH-PORT-9", projected.AuthorizationReference);
        Assert.Equal("qa.lead", projected.AuthorizedBy);
        Assert.Equal("AuthorizationPort", projected.AuthorizationMethod);
        Assert.Equal(authorizedAt, projected.AuthorizedAtUtc);
    }

    [Fact]
    public async Task Orchestrator_PortDenialOverridesCallerAssertionAndKeepsNa()
    {
        var env = await TestEnvironment.CreateAsync();
        await using var _ = env;
        await SeedAuthTestItemAsync(env);

        var authorizer = new DelegateAuthorizer(_ => Result<ApplicabilityOverrideAuthorization>.Ok(
            new ApplicabilityOverrideAuthorization(false, Reason: "role forbidden")));

        var orchestrator = env.CreateOrchestrator(authorizer);
        var result = await orchestrator.EvaluateAsync(new EvaluationRequest
        {
            TestItemId = "ITEM-AUTH",
            Inputs = new Dictionary<string, object?> { ["Feature"] = true },
            ApplicabilityOverrides = new[]
            {
                new ApplicabilityOverrideDirective(
                    ApplicabilityTargetType.Parameter,
                    "ParamA",
                    ForceApplicable: true,
                    ReasonCode: "ORDER_FORCE",
                    AuthorizationReference: "REQ-1",
                    IsAuthorized: true)
            }
        });

        Assert.True(result.IsSuccess, result.Error?.Message);
        var run = result.Value!;
        Assert.Equal(EvaluationOutcome.Completed, run.Outcome);
        Assert.Equal("N/A", run.Parameters["ParamA"]);
        var decision = Assert.Single(
            run.ApplicabilityDecisions,
            item => item.TargetType == ApplicabilityTargetType.Parameter && item.TargetKey == "ParamA");
        Assert.Equal(ApplicabilityDecisionOutcome.NotApplicable, decision.Outcome);
        Assert.Contains(run.Diagnostics, diagnostic =>
            diagnostic.Code == HostRuntimeDiagnosticCodes.ApplicabilityOverrideUnauthorized &&
            diagnostic.Message.Contains("role forbidden", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Orchestrator_CallerAssertionRequiresAuthorizationReference()
    {
        var env = await TestEnvironment.CreateAsync();
        await using var _ = env;
        await SeedAuthTestItemAsync(env);

        var orchestrator = env.CreateOrchestrator();
        var result = await orchestrator.EvaluateAsync(new EvaluationRequest
        {
            TestItemId = "ITEM-AUTH",
            Inputs = new Dictionary<string, object?> { ["Feature"] = true },
            ApplicabilityOverrides = new[]
            {
                new ApplicabilityOverrideDirective(
                    ApplicabilityTargetType.Parameter,
                    "ParamA",
                    ForceApplicable: true,
                    ReasonCode: "ORDER_FORCE",
                    AuthorizationReference: null,
                    IsAuthorized: true)
            }
        });

        Assert.True(result.IsSuccess, result.Error?.Message);
        var run = result.Value!;
        Assert.Equal(EvaluationOutcome.Completed, run.Outcome);
        Assert.Equal("N/A", run.Parameters["ParamA"]);
        Assert.Contains(run.Diagnostics, diagnostic =>
            diagnostic.Code == HostRuntimeDiagnosticCodes.ApplicabilityOverrideUnauthorized &&
            diagnostic.Message.Contains("AuthorizationReference", StringComparison.OrdinalIgnoreCase));
    }

    private static async Task SeedAuthTestItemAsync(TestEnvironment env)
    {
        var testItem = TestItem.Create(
            TestItemId.Create("ITEM-AUTH"),
            "Authorization Test",
            "授权测试",
            null,
            TestGroup.Physics,
            status: TestItemStatus.Active);
        testItem.AddRequirementGroup("Base");
        testItem.AddRequirement("Base", "ParamA", isRequired: false);
        await env.TestItems.AddAsync(testItem);

        var naPolicy = ApplicabilityPolicy.Create(
            "ParamNa",
            RuleSetScopeType.TestItem,
            "ITEM-AUTH",
            ApplicabilityTargetType.Parameter,
            "ParamA",
            Comparison("Feature", "Equal", "true"),
            ApplicabilityOutcome.NotApplicable,
            "PARAM_NA",
            "Parameter excluded.",
            "1.0");
        naPolicy.ChangeStatus(ScopeStatus.Active);
        await env.ApplicabilityPolicies.AddAsync(naPolicy);
        await env.Context.SaveChangesAsync();
    }

    private static string Comparison(string fieldPath, string @operator, string literalJson)
        => $"{{\"$type\":\"comparison\",\"left\":{{\"$type\":\"field\",\"path\":\"{fieldPath}\"}},\"operator\":\"{@operator}\",\"right\":{{\"$type\":\"literal\",\"value\":{literalJson}}}}}";

    private sealed class DelegateAuthorizer : IApplicabilityOverrideAuthorizer
    {
        private readonly Func<ApplicabilityOverrideAuthorizationContext, Result<ApplicabilityOverrideAuthorization>> _handler;

        public DelegateAuthorizer(Func<ApplicabilityOverrideAuthorizationContext, Result<ApplicabilityOverrideAuthorization>> handler)
        {
            _handler = handler;
        }

        public int Calls { get; private set; }

        public Task<Result<ApplicabilityOverrideAuthorization>> AuthorizeAsync(
            ApplicabilityOverrideAuthorizationContext context,
            CancellationToken cancellationToken = default)
        {
            Calls++;
            return Task.FromResult(_handler(context));
        }
    }

    private sealed class TestEnvironment : IAsyncDisposable
    {
        private TestEnvironment(
            HostDbContext context,
            MutableClock clock,
            TestItemRepository testItems,
            StandardRepository standards,
            StandardFamilyRepository families,
            BuyerRepository buyers,
            RuleSetPublicationRepository publications,
            TestItemStandardBindingRepository bindings,
            RequirementPolicyRepository requirementPolicies,
            ApplicabilityPolicyRepository applicabilityPolicies,
            ParamDefinitionRepository paramDefinitions)
        {
            Context = context;
            Clock = clock;
            TestItems = testItems;
            Standards = standards;
            Families = families;
            Buyers = buyers;
            Publications = publications;
            Bindings = bindings;
            RequirementPolicies = requirementPolicies;
            ApplicabilityPolicies = applicabilityPolicies;
            ParamDefinitions = paramDefinitions;
        }

        public HostDbContext Context { get; }
        public MutableClock Clock { get; }
        public TestItemRepository TestItems { get; }
        public StandardRepository Standards { get; }
        public StandardFamilyRepository Families { get; }
        public BuyerRepository Buyers { get; }
        public RuleSetPublicationRepository Publications { get; }
        public TestItemStandardBindingRepository Bindings { get; }
        public RequirementPolicyRepository RequirementPolicies { get; }
        public ApplicabilityPolicyRepository ApplicabilityPolicies { get; }
        public ParamDefinitionRepository ParamDefinitions { get; }

        public static Task<TestEnvironment> CreateAsync()
        {
            var options = new DbContextOptionsBuilder<HostDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
                .Options;
            var clock = new MutableClock(new DateTime(2026, 12, 25, 9, 0, 0, DateTimeKind.Utc));
            var context = new HostDbContext(options, clock);
            var env = new TestEnvironment(
                context,
                clock,
                new TestItemRepository(context),
                new StandardRepository(context),
                new StandardFamilyRepository(context),
                new BuyerRepository(context),
                new RuleSetPublicationRepository(context),
                new TestItemStandardBindingRepository(context),
                new RequirementPolicyRepository(context),
                new ApplicabilityPolicyRepository(context),
                new ParamDefinitionRepository(context));
            return Task.FromResult(env);
        }

        public EvaluationOrchestrator CreateOrchestrator(IApplicabilityOverrideAuthorizer? authorizer = null)
        {
            var evaluator = new ConditionEvaluator();
            var runtime = new ParamEngineRuntime(new ScopedRuleSetProvider(Publications), evaluator);
            var packageResolver = new PackageSelectionResolver(Buyers, Standards);
            var applicabilityResolver = new ApplicabilityResolver(
                ApplicabilityPolicies,
                Standards,
                evaluator,
                authorizer,
                Bindings,
                Clock);
            var planResolver = new EvaluationPlanResolver(
                TestItems,
                Standards,
                Families,
                Buyers,
                Bindings,
                RequirementPolicies,
                Publications,
                new CapabilityProviderCatalog(Context),
                evaluator);
            return new EvaluationOrchestrator(
                packageResolver,
                applicabilityResolver,
                planResolver,
                runtime,
                ParamDefinitions,
                Clock);
        }

        public ValueTask DisposeAsync() => Context.DisposeAsync();
    }

    private sealed class MutableClock : IClock
    {
        public MutableClock(DateTime utcNow) => UtcNow = utcNow;
        public DateTime UtcNow { get; set; }
    }
}
