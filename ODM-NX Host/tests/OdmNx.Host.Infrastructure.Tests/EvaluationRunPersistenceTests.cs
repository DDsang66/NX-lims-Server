using Microsoft.EntityFrameworkCore;
using OdmNx.Host.Application.Contracts;
using OdmNx.Host.Application.Exchange;
using OdmNx.Host.Application.Interfaces;
using OdmNx.Host.Application.Orchestration;
using OdmNx.Host.Application.Services;
using OdmNx.Host.Domain.Aggregates.ParameterScopes;
using OdmNx.Host.Domain.Aggregates.ParamDefinitions;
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

public sealed class EvaluationRunPersistenceTests
{
    [Fact]
    public async Task EvaluateAndStore_PersistsReadsBackAndQueries()
    {
        var env = await TestEnvironment.CreateAsync();
        await using var _ = env;

        var result = await env.Service.EvaluateAndStoreAsync(new EvaluationRequest
        {
            TestItemId = "ITEM-1",
            StandardIds = new[] { "MAIN" },
            Inputs = new Dictionary<string, object?> { ["Run"] = true },
            ExternalReference = "EXT-001",
            TraceLevel = EvaluationTraceLevel.Rules
        });

        Assert.True(result.IsSuccess, result.Error?.Message + " " + string.Join("; ", result.Error?.Details ?? Array.Empty<string>()));
        var run = result.Value!;
        Assert.Equal("v1", run.Parameters["ResultText"]);

        var recordResult = await env.Service.GetRecordAsync(run.RunId);
        Assert.True(recordResult.IsSuccess);
        var record = recordResult.Value!;
        Assert.Equal("ITEM-1", record.TestItemId);
        Assert.Equal("EXT-001", record.ExternalReference);
        Assert.Equal(EvaluationOutcome.Completed, record.Outcome);
        Assert.Equal(ValidationStatus.Valid, record.ValidationStatus);
        Assert.False(record.TraceTruncated);
        Assert.Equal(EvaluationRunRecordVersion.Current, record.RecordVersion);
        Assert.Equal(new[] { "MAIN" }, record.StandardIds);
        Assert.False(string.IsNullOrWhiteSpace(record.RequestJson));
        Assert.False(string.IsNullOrWhiteSpace(record.ResultJson));

        var retrieved = await env.Service.GetResultAsync(run.RunId);
        Assert.True(retrieved.IsSuccess);
        Assert.Equal("v1", retrieved.Value!.Parameters["ResultText"]);
        Assert.Equal(run.Plan!.Layers.Count, retrieved.Value.Plan!.Layers.Count);

        var query = await env.Service.QueryAsync(new EvaluationRunQuery(
            TestItemId: "ITEM-1",
            ExternalReference: "EXT-001",
            Outcome: EvaluationOutcome.Completed,
            ValidationStatus: ValidationStatus.Valid,
            RequiresManualReview: false));
        Assert.True(query.IsSuccess);
        Assert.Equal(1, query.Value!.TotalCount);
        var summary = Assert.Single(query.Value.Items);
        Assert.Equal(run.RunId, summary.RunId);

        var empty = await env.Service.QueryAsync(new EvaluationRunQuery(ExternalReference: "NO-SUCH"));
        Assert.True(empty.IsSuccess);
        Assert.Equal(0, empty.Value!.TotalCount);
        Assert.Empty(empty.Value.Items);
    }

    [Fact]
    public async Task DeterministicReplay_UsesStoredPlanAndArchivedSnapshot_WhileCurrentReevaluateUsesNewConfig()
    {
        var env = await TestEnvironment.CreateAsync();
        await using var _ = env;

        var result = await env.Service.EvaluateAndStoreAsync(new EvaluationRequest
        {
            TestItemId = "ITEM-1",
            StandardIds = new[] { "MAIN" },
            Inputs = new Dictionary<string, object?> { ["Run"] = true },
            ExternalReference = "EXT-REPLAY"
        });
        Assert.True(result.IsSuccess, result.Error?.Message);
        var runId = result.Value!.RunId;

        // 归档 v1，启用 v2，并把当前配置指向 v2；正常求值只能看到 v2。
        await env.ArchiveV1AndActivateV2Async();

        var replay = await env.Service.ReplayAsync(runId);
        Assert.True(replay.IsSuccess, replay.Error?.Message);
        var replayResult = replay.Value!;
        Assert.True(replayResult.IsMatch, string.Join("; ", replayResult.Differences.Select(d => $"{d.Path}: {d.Message}")));
        Assert.Empty(replayResult.Differences);
        Assert.Equal("v1", replayResult.Replayed.Parameters["ResultText"]);
        Assert.False(replayResult.TraceTruncated);

        var reevaluated = await env.Service.ReevaluateWithCurrentConfigAsync(runId);
        Assert.True(reevaluated.IsSuccess, reevaluated.Error?.Message);
        Assert.Equal("v2", reevaluated.Value!.Parameters["ResultText"]);

        // 原始记录未被当前配置重评估覆盖。
        var stored = await env.Service.GetResultAsync(runId);
        Assert.True(stored.IsSuccess);
        Assert.Equal("v1", stored.Value!.Parameters["ResultText"]);
    }

    [Fact]
    public async Task TraceTruncation_MarksFlagAndReplayStillMatchesWithoutRuleTraces()
    {
        var env = await TestEnvironment.CreateAsync(maxResultJsonBytes: 200);
        await using var _ = env;

        var result = await env.Service.EvaluateAndStoreAsync(new EvaluationRequest
        {
            TestItemId = "ITEM-1",
            StandardIds = new[] { "MAIN" },
            Inputs = new Dictionary<string, object?> { ["Run"] = true }
        });
        Assert.True(result.IsSuccess, result.Error?.Message);

        var record = (await env.Service.GetRecordAsync(result.Value!.RunId)).Value!;
        Assert.True(record.TraceTruncated);

        var storedResult = (await env.Service.GetResultAsync(result.Value.RunId)).Value!;
        Assert.Equal("v1", storedResult.Parameters["ResultText"]);
        Assert.All(storedResult.LayerExecutions, execution => Assert.Empty(execution.RuleTraces));

        var replay = await env.Service.ReplayAsync(result.Value.RunId);
        Assert.True(replay.IsSuccess, replay.Error?.Message);
        Assert.True(replay.Value!.TraceTruncated);
        Assert.True(replay.Value.IsMatch, string.Join("; ", replay.Value.Differences.Select(d => $"{d.Path}: {d.Message}")));
    }

    [Fact]
    public async Task FailedEvaluation_IsNotStored()
    {
        var env = await TestEnvironment.CreateAsync();
        await using var _ = env;

        var result = await env.Service.EvaluateAndStoreAsync(new EvaluationRequest
        {
            TestItemId = "MISSING-ITEM",
            StandardIds = new[] { "MAIN" }
        });

        Assert.True(result.IsFailure);
        Assert.Equal(HostErrorCodes.NotFound, result.Error!.Code);

        var query = await env.Service.QueryAsync(new EvaluationRunQuery());
        Assert.True(query.IsSuccess);
        Assert.Equal(0, query.Value!.TotalCount);
    }

    [Fact]
    public void ExchangeRequest_RoundTripsAndIgnoresUnknownFields()
    {
        var request = new EvaluationRequest
        {
            TestItemId = "ITEM-1",
            StandardIds = new[] { "MAIN" },
            BuyerId = "BUYER-1",
            PackageSelections = new[] { new PackageSelectionInput("PKG-1", "L-1") },
            Inputs = new Dictionary<string, object?>
            {
                ["Run"] = true,
                ["Nested"] = new Dictionary<string, object?>
                {
                    ["Count"] = 2,
                    ["Text"] = "x"
                }
            },
            CapabilitySelections = new[] { new CapabilitySelectionInput("PreWashProcedure", "Standard:ISO-6330") },
            ApplicabilityOverrides = new[]
            {
                new ApplicabilityOverrideDirective(
                    ApplicabilityTargetType.Parameter,
                    "ResultText",
                    ForceApplicable: true,
                    ReasonCode: "ORDER_FORCE",
                    ReasonText: "forced",
                    AuthorizationReference: "AUTH-1",
                    IsAuthorized: true)
            },
            TraceLevel = EvaluationTraceLevel.Rules,
            ExternalReference = "EXT-EXCHANGE"
        };

        var json = EvaluationExchangeJson.SerializeRequest(request);
        Assert.Contains("\"contractVersion\":\"1.0\"", json);
        Assert.Contains("\"traceLevel\":\"Rules\"", json);
        Assert.Contains("\"targetType\":\"Parameter\"", json);

        var withUnknown = json.Replace(
            "\"externalReference\"",
            "\"futureOptionalField\":{\"x\":1},\"externalReference\"",
            StringComparison.Ordinal);
        var parsed = EvaluationExchangeJson.DeserializeRequest(withUnknown);
        Assert.True(parsed.IsSuccess, parsed.Error?.Message);
        var internalRequest = parsed.Value!;
        Assert.Equal("ITEM-1", internalRequest.TestItemId);
        Assert.Equal("BUYER-1", internalRequest.BuyerId);
        Assert.Equal("EXT-EXCHANGE", internalRequest.ExternalReference);
        Assert.Equal(EvaluationTraceLevel.Rules, internalRequest.TraceLevel);
        Assert.Equal("PKG-1", Assert.Single(internalRequest.PackageSelections).PackageId);
        Assert.Equal("PreWashProcedure", Assert.Single(internalRequest.CapabilitySelections).Capability);
        Assert.True(Assert.Single(internalRequest.ApplicabilityOverrides).IsAuthorized);
        var nested = Assert.IsType<Dictionary<string, object?>>(internalRequest.Inputs["Nested"]);
        Assert.Equal(2L, Convert.ToInt64(nested["Count"]));
        Assert.Equal("x", nested["Text"]);
    }

    [Fact]
    public void ExchangeRequest_RejectsUnsupportedVersionAndTraceLevel()
    {
        var request = new EvaluationRequest { TestItemId = "ITEM-1", StandardIds = new[] { "MAIN" } };
        var json = EvaluationExchangeJson.SerializeRequest(request);

        var wrongVersion = EvaluationExchangeJson.DeserializeRequest(
            json.Replace("\"contractVersion\":\"1.0\"", "\"contractVersion\":\"2.0\"", StringComparison.Ordinal));
        Assert.True(wrongVersion.IsFailure);
        Assert.Equal(HostErrorCodes.InvalidRequest, wrongVersion.Error!.Code);

        var wrongTrace = EvaluationExchangeJson.DeserializeRequest(
            json.Replace("\"traceLevel\":\"Rules\"", "\"traceLevel\":\"Verbose\"", StringComparison.Ordinal));
        Assert.True(wrongTrace.IsFailure);
        Assert.Equal(HostErrorCodes.InvalidRequest, wrongTrace.Error!.Code);
    }

    [Fact]
    public async Task ExchangeSuccessResponse_RoundTripsFullResult()
    {
        var env = await TestEnvironment.CreateAsync();
        await using var _ = env;

        var evaluated = await env.Service.EvaluateAndStoreAsync(new EvaluationRequest
        {
            TestItemId = "ITEM-1",
            StandardIds = new[] { "MAIN" },
            Inputs = new Dictionary<string, object?> { ["Run"] = true },
            ExternalReference = "EXT-EXCHANGE"
        });
        Assert.True(evaluated.IsSuccess, evaluated.Error?.Message);

        var json = EvaluationExchangeJson.SerializeSuccess(evaluated.Value!);
        Assert.Contains("\"contractVersion\":\"1.0\"", json);
        Assert.Contains("\"success\":true", json);
        Assert.Contains("\"conditionResult\":\"True\"", json);

        var parsed = EvaluationExchangeJson.DeserializeSuccess(json);
        Assert.True(parsed.IsSuccess, parsed.Error?.Message);
        var data = parsed.Value!;
        Assert.Equal(evaluated.Value!.RunId, data.RunId);
        Assert.Equal(EvaluationOutcome.Completed, data.Outcome);
        Assert.Equal("EXT-EXCHANGE", data.ExternalReference);
        Assert.Equal("v1", data.Parameters["ResultText"]);

        var plan = Assert.IsType<EvaluationExchangePlanSnapshotV1>(data.Plan);
        var layer = Assert.Single(plan.Layers);
        Assert.Equal("Standard:MAIN", layer.LayerKey);
        var requirement = Assert.Single(plan.Requirements);
        Assert.Equal("ResultText", requirement.ParamName);
        Assert.True(requirement.IsEligibleAsCondition);

        Assert.Equal(ValidationStatus.Valid, data.Validation.Status);
        Assert.Equal("ResultText", Assert.Single(data.Validation.Items).ParamName);
        Assert.Equal("ResultText", Assert.Single(data.Validation.ParameterValidations).ParamName);

        var resolution = Assert.Single(data.ParameterResolutions, item => item.IsSelected && item.ParamName == "ResultText");
        Assert.Equal("Standard:MAIN", resolution.SourceLayerKey);
        Assert.True(resolution.IsEligibleAsCondition);

        var execution = Assert.Single(data.LayerExecutions);
        var trace = Assert.Single(execution.RuleTraces);
        Assert.Equal("R-MAIN", trace.RuleId);
        Assert.Equal("True", trace.ConditionResult);
        Assert.True(trace.Matched);
    }

    [Fact]
    public void ExchangeErrorResponse_RoundTripsError()
    {
        var error = new ApplicationError(
            HostErrorCodes.ConfigurationConflict,
            "conflict",
            new[] { "detail-1", "detail-2" });

        var json = EvaluationExchangeJson.SerializeError(error);
        Assert.Contains("\"success\":false", json);
        Assert.DoesNotContain("\"data\"", json);

        var parsed = EvaluationExchangeJson.DeserializeError(json);
        Assert.True(parsed.IsSuccess, parsed.Error?.Message);
        Assert.Equal(HostErrorCodes.ConfigurationConflict, parsed.Value!.Code);
        Assert.Equal("conflict", parsed.Value.Message);
        Assert.Equal(new[] { "detail-1", "detail-2" }, parsed.Value.Details);
    }

    private sealed class TestEnvironment : IAsyncDisposable
    {
        private TestEnvironment(
            HostDbContext context,
            MutableClock clock,
            StandardRepository standards,
            RuleSetPublicationRepository publications,
            EvaluationRunService service,
            EvaluationOrchestrator orchestrator)
        {
            Context = context;
            Clock = clock;
            Standards = standards;
            Publications = publications;
            Service = service;
            Orchestrator = orchestrator;
        }

        public HostDbContext Context { get; }
        public MutableClock Clock { get; }
        public StandardRepository Standards { get; }
        public RuleSetPublicationRepository Publications { get; }
        public EvaluationRunService Service { get; }
        public EvaluationOrchestrator Orchestrator { get; }

        public static async Task<TestEnvironment> CreateAsync(int? maxResultJsonBytes = null)
        {
            var options = new DbContextOptionsBuilder<HostDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
                .Options;
            var clock = new MutableClock(new DateTime(2026, 12, 25, 9, 0, 0, DateTimeKind.Utc));
            var context = new HostDbContext(options, clock);

            var testItems = new TestItemRepository(context);
            var standards = new StandardRepository(context);
            var families = new StandardFamilyRepository(context);
            var buyers = new BuyerRepository(context);
            var publications = new RuleSetPublicationRepository(context);
            var bindings = new TestItemStandardBindingRepository(context);
            var requirementPolicies = new RequirementPolicyRepository(context);
            var applicabilityPolicies = new ApplicabilityPolicyRepository(context);
            var paramDefinitions = new ParamDefinitionRepository(context);

            var definition = ParamDefinition.Create(ParamDefinitionId.Create("ResultText"), ParamValueType.String);
            definition.Activate();
            await paramDefinitions.AddAsync(definition);
            await context.SaveChangesAsync();

            var item = TestItem.Create(
                TestItemId.Create("ITEM-1"),
                "Test Item",
                "测试项",
                null,
                TestGroup.Physics,
                status: TestItemStatus.Active);
            item.AddRequirementGroup("Base");
            item.AddRequirement("Base", "ResultText");
            await testItems.AddAsync(item);

            var main = Standard.Create(
                StandardId.Create("MAIN"),
                "Main method",
                ruleSetRef: "Standard:MAIN@1.0.0",
                status: ScopeStatus.Active);
            main.SetContribution("ResultText", isDefaultProducer: true, priority: 10);
            await standards.AddAsync(main);

            var v1 = RuleSetPublication.Create(
                RuleSetScopeType.Standard,
                "MAIN",
                "1.0.0",
                "1.0",
                RuleSetJson("1.0.0", "R-MAIN", "v1"));
            v1.Publish(clock.UtcNow, "seed");
            v1.Activate(clock.UtcNow, "seed");
            await publications.AddAsync(v1);
            await context.SaveChangesAsync();

            var evaluator = new ConditionEvaluator();
            var runtime = new ParamEngineRuntime(new ScopedRuleSetProvider(publications), evaluator);
            var replayRuntime = new ReplayEvaluationRuntime(publications, evaluator);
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
                clock,
                replayRuntime);

            var store = new EvaluationRunStore(context);
            var persistenceOptions = new EvaluationRunPersistenceOptions();
            if (maxResultJsonBytes.HasValue)
                persistenceOptions.MaxResultJsonBytes = maxResultJsonBytes.Value;
            var service = new EvaluationRunService(orchestrator, store, clock, persistenceOptions);

            return new TestEnvironment(context, clock, standards, publications, service, orchestrator);
        }

        public async Task ArchiveV1AndActivateV2Async()
        {
            var v1 = await Publications.GetByReferenceAsync("Standard:MAIN@1.0.0");
            Assert.NotNull(v1);
            v1!.Archive();
            Publications.Update(v1);

            var v2 = RuleSetPublication.Create(
                RuleSetScopeType.Standard,
                "MAIN",
                "2.0.0",
                "1.0",
                RuleSetJson("2.0.0", "R-MAIN", "v2"));
            v2.Publish(Clock.UtcNow, "seed");
            v2.Activate(Clock.UtcNow, "seed");
            await Publications.AddAsync(v2);

            var main = await Standards.GetByIdAsync(StandardId.Create("MAIN"));
            Assert.NotNull(main);
            main!.UpdateBasicInfo(
                main.Name,
                main.FamilyId,
                main.Description,
                "Standard:MAIN@2.0.0",
                main.ProvidedCapabilities,
                main.SourcePriority);
            Standards.Update(main);
            await Context.SaveChangesAsync();
        }

        public ValueTask DisposeAsync() => Context.DisposeAsync();
    }

    private static string RuleSetJson(string version, string ruleId, string value)
        => $"{{\"version\":\"{version}\",\"schemaVersion\":\"1.0\",\"rules\":[" +
           $"{{\"ruleId\":\"{ruleId}\",\"priority\":10," +
           $"\"condition\":{{\"$type\":\"comparison\",\"left\":{{\"$type\":\"field\",\"path\":\"Run\"}},\"operator\":\"Equal\",\"right\":{{\"$type\":\"literal\",\"value\":true}}}}," +
           $"\"actions\":[{{\"targetParameter\":\"ResultText\",\"value\":{{\"$type\":\"literal\",\"value\":\"{value}\"}}}}]}}" +
           "]}";

    private sealed class MutableClock : IClock
    {
        public MutableClock(DateTime utcNow) => UtcNow = utcNow;
        public DateTime UtcNow { get; set; }
    }
}
