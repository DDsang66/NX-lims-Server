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
using OdmNx.ParamEngine.Core.Expressions;
using Xunit;

namespace OdmNx.Host.Infrastructure.Tests;

/// <summary>
/// P8-08 批量求值协议：薄信封、逐项独立、顺序保持、部分失败隔离、逐项持久化与 JSON 编解码。
/// </summary>
public sealed class EvaluationBatchTests
{
    [Fact]
    public async Task Batch_ExecutesIndependently_PreservesOrderAndPersistsOnlySucceededRuns()
    {
        var env = await TestEnvironment.CreateAsync();
        await using var _ = env;

        var valid = EvaluationExchangeMapper.ToExternal(new EvaluationRequest
        {
            TestItemId = "ITEM-1",
            StandardIds = new[] { "MAIN" },
            Inputs = new Dictionary<string, object?> { ["Run"] = true },
            ExternalReference = "BATCH-ITEM-1"
        });
        var missingItem = EvaluationExchangeMapper.ToExternal(new EvaluationRequest
        {
            TestItemId = "MISSING-ITEM",
            StandardIds = new[] { "MAIN" }
        });
        var invalidTrace = valid with { TraceLevel = "Verbose" };

        var result = await env.BatchService.EvaluateAsync(new EvaluationBatchRequestV1
        {
            Items = new[]
            {
                new EvaluationBatchItemRequestV1 { ItemKey = "ok", Request = valid },
                new EvaluationBatchItemRequestV1 { ItemKey = "missing", Request = missingItem },
                new EvaluationBatchItemRequestV1 { ItemKey = "bad-trace", Request = invalidTrace },
                new EvaluationBatchItemRequestV1 { ItemKey = "missing-request", Request = null }
            }
        });

        Assert.True(result.IsSuccess, result.Error?.Message);
        var batch = result.Value!;
        Assert.NotEqual(Guid.Empty, batch.BatchId);
        Assert.Equal(env.Clock.UtcNow, batch.EvaluatedAtUtc);

        Assert.Equal(4, batch.Summary.Total);
        Assert.Equal(1, batch.Summary.Succeeded);
        Assert.Equal(3, batch.Summary.Failed);
        Assert.Equal(0, batch.Summary.RequiresManualReview);

        Assert.Equal(
            new[] { "ok", "missing", "bad-trace", "missing-request" },
            batch.Items.Select(item => item.ItemKey).ToArray());

        var success = batch.Items[0];
        Assert.True(success.Success);
        Assert.Null(success.Error);
        var data = Assert.IsType<EvaluationExchangeResultV1>(success.Data);
        Assert.Equal(EvaluationOutcome.Completed, data.Outcome);
        Assert.Equal("v1", data.Parameters["ResultText"]);
        Assert.Equal(ValidationStatus.Valid, data.Validation.Status);
        Assert.Equal("BATCH-ITEM-1", data.ExternalReference);
        Assert.Null(data.Validation.SourceConflicts.FirstOrDefault());

        var missing = batch.Items[1];
        Assert.False(missing.Success);
        Assert.Null(missing.Data);
        Assert.Equal(HostErrorCodes.NotFound, Assert.IsType<EvaluationExchangeErrorV1>(missing.Error).Code);

        var badTrace = batch.Items[2];
        Assert.False(badTrace.Success);
        Assert.Equal(HostErrorCodes.InvalidRequest, Assert.IsType<EvaluationExchangeErrorV1>(badTrace.Error).Code);

        var missingRequest = batch.Items[3];
        Assert.False(missingRequest.Success);
        Assert.Equal(HostErrorCodes.InvalidRequest, Assert.IsType<EvaluationExchangeErrorV1>(missingRequest.Error).Code);

        var runs = await env.RunService.QueryAsync(new EvaluationRunQuery());
        Assert.True(runs.IsSuccess, runs.Error?.Message);
        var summary = Assert.Single(runs.Value!.Items);
        Assert.Equal(data.RunId, summary.RunId);
        Assert.Equal(1, runs.Value.TotalCount);
    }

    [Fact]
    public async Task Batch_CountsManualReviewItemsAsSucceeded()
    {
        var env = await TestEnvironment.CreateAsync();
        await using var _ = env;

        var request = EvaluationExchangeMapper.ToExternal(new EvaluationRequest
        {
            TestItemId = "ITEM-1",
            StandardIds = new[] { "MAIN" },
            Inputs = new Dictionary<string, object?> { ["Run"] = false }
        });

        var result = await env.BatchService.EvaluateAsync(new EvaluationBatchRequestV1
        {
            Items = new[] { new EvaluationBatchItemRequestV1 { ItemKey = "needs-review", Request = request } }
        });

        Assert.True(result.IsSuccess, result.Error?.Message);
        var batch = result.Value!;
        Assert.Equal(1, batch.Summary.Total);
        Assert.Equal(1, batch.Summary.Succeeded);
        Assert.Equal(0, batch.Summary.Failed);
        Assert.Equal(1, batch.Summary.RequiresManualReview);

        var item = Assert.Single(batch.Items);
        Assert.True(item.Success);
        var data = Assert.IsType<EvaluationExchangeResultV1>(item.Data);
        Assert.Equal(ValidationStatus.NeedsManualReview, data.Validation.Status);
        Assert.True(data.Validation.RequiresManualReview);
        Assert.False(data.Parameters.ContainsKey("ResultText"));
    }

    [Fact]
    public async Task Batch_RejectsInvalidEnvelopeAsBatchLevelError()
    {
        var env = await TestEnvironment.CreateAsync(maxItems: 2);
        await using var _ = env;

        var request = EvaluationExchangeMapper.ToExternal(new EvaluationRequest
        {
            TestItemId = "ITEM-1",
            StandardIds = new[] { "MAIN" }
        });
        EvaluationBatchItemRequestV1 Item(string key) =>
            new() { ItemKey = key, Request = request };

        var cases = new[]
        {
            new EvaluationBatchRequestV1 { Items = Array.Empty<EvaluationBatchItemRequestV1>() },
            new EvaluationBatchRequestV1
            {
                ContractVersion = "2.0",
                Items = new[] { Item("a") }
            },
            new EvaluationBatchRequestV1
            {
                Items = new[] { Item("dup"), Item("DUP") }
            },
            new EvaluationBatchRequestV1
            {
                Items = new[] { Item(" ") }
            },
            new EvaluationBatchRequestV1
            {
                Items = new[] { Item("1"), Item("2"), Item("3") }
            },
            new EvaluationBatchRequestV1
            {
                Items = new EvaluationBatchItemRequestV1[] { null! }
            }
        };

        foreach (var invalid in cases)
        {
            var result = await env.BatchService.EvaluateAsync(invalid);
            Assert.True(result.IsFailure);
            Assert.Equal(HostErrorCodes.InvalidRequest, result.Error!.Code);
        }

        var runs = await env.RunService.QueryAsync(new EvaluationRunQuery());
        Assert.True(runs.IsSuccess);
        Assert.Equal(0, runs.Value!.TotalCount);
    }

    [Fact]
    public void BatchJson_RoundTripsAndIgnoresUnknownFields()
    {
        var request = new EvaluationBatchRequestV1
        {
            Items = new[]
            {
                new EvaluationBatchItemRequestV1
                {
                    ItemKey = "item-1",
                    Request = EvaluationExchangeMapper.ToExternal(new EvaluationRequest
                    {
                        TestItemId = "ITEM-1",
                        StandardIds = new[] { "MAIN" },
                        Inputs = new Dictionary<string, object?>
                        {
                            ["Run"] = true,
                            ["Nested"] = new Dictionary<string, object?> { ["Count"] = 2 }
                        },
                        ExternalReference = "EXT-BATCH"
                    })
                }
            }
        };

        var json = EvaluationBatchJson.SerializeRequest(request);
        Assert.Contains("\"contractVersion\":\"1.0\"", json);
        Assert.Contains("\"itemKey\":\"item-1\"", json);

        var withUnknown = json.Replace(
            "\"items\"",
            "\"futureOptionalField\":{\"x\":1},\"items\"",
            StringComparison.Ordinal);
        var parsed = EvaluationBatchJson.DeserializeRequest(withUnknown);
        Assert.True(parsed.IsSuccess, parsed.Error?.Message);
        var item = Assert.Single(parsed.Value!.Items);
        Assert.Equal("item-1", item.ItemKey);
        Assert.NotNull(item.Request);
        Assert.Equal("ITEM-1", item.Request!.TestItemId);
        Assert.Equal("EXT-BATCH", item.Request.ExternalReference);
        var nested = Assert.IsType<Dictionary<string, object?>>(item.Request.Inputs["Nested"]);
        Assert.Equal(2L, Convert.ToInt64(nested["Count"]));

        var wrongVersion = EvaluationBatchJson.DeserializeRequest(
            json.Replace("\"contractVersion\":\"1.0\"", "\"contractVersion\":\"2.0\"", StringComparison.Ordinal));
        Assert.True(wrongVersion.IsFailure);
        Assert.Equal(HostErrorCodes.InvalidRequest, wrongVersion.Error!.Code);
    }

    [Fact]
    public void BatchJson_RoundTripsSuccessAndErrorEnvelopes()
    {
        var runId = Guid.NewGuid();
        var result = new EvaluationBatchResultV1
        {
            BatchId = Guid.NewGuid(),
            EvaluatedAtUtc = new DateTime(2026, 12, 25, 10, 0, 0, DateTimeKind.Utc),
            Summary = new EvaluationBatchSummaryV1
            {
                Total = 2,
                Succeeded = 1,
                Failed = 1,
                RequiresManualReview = 0
            },
            Items = new[]
            {
                new EvaluationBatchItemResultV1
                {
                    ItemKey = "ok",
                    Success = true,
                    Data = new EvaluationExchangeResultV1
                    {
                        RunId = runId,
                        Outcome = EvaluationOutcome.Completed,
                        TestItemId = "ITEM-1"
                    }
                },
                new EvaluationBatchItemResultV1
                {
                    ItemKey = "bad",
                    Success = false,
                    Error = new EvaluationExchangeErrorV1(
                        HostErrorCodes.NotFound,
                        "missing",
                        new[] { "detail" })
                }
            }
        };

        var json = EvaluationBatchJson.SerializeSuccess(result);
        Assert.Contains("\"contractVersion\":\"1.0\"", json);
        Assert.Contains("\"success\":true", json);
        Assert.DoesNotContain("\"error\":null", json, StringComparison.Ordinal);
        Assert.DoesNotContain("\"data\":null", json, StringComparison.Ordinal);

        var parsed = EvaluationBatchJson.DeserializeSuccess(json);
        Assert.True(parsed.IsSuccess, parsed.Error?.Message);
        Assert.Equal(result.BatchId, parsed.Value!.BatchId);
        Assert.Equal(2, parsed.Value.Summary.Total);
        Assert.Equal(runId, parsed.Value.Items[0].Data!.RunId);
        Assert.Equal(HostErrorCodes.NotFound, parsed.Value.Items[1].Error!.Code);

        var error = new ApplicationError(
            HostErrorCodes.InvalidRequest,
            "batch invalid",
            new[] { "100" });
        var errorJson = EvaluationBatchJson.SerializeError(error);
        var errorParsed = EvaluationBatchJson.DeserializeError(errorJson);
        Assert.True(errorParsed.IsSuccess, errorParsed.Error?.Message);
        Assert.Equal(HostErrorCodes.InvalidRequest, errorParsed.Value!.Code);
        Assert.Equal("batch invalid", errorParsed.Value.Message);
        Assert.Equal(new[] { "100" }, errorParsed.Value.Details);

        var wrongVersion = EvaluationBatchJson.DeserializeSuccess(
            json.Replace("\"contractVersion\":\"1.0\"", "\"contractVersion\":\"2.0\"", StringComparison.Ordinal));
        Assert.True(wrongVersion.IsFailure);
    }

    private sealed class TestEnvironment : IAsyncDisposable
    {
        private TestEnvironment(
            HostDbContext context,
            MutableClock clock,
            EvaluationRunService runService,
            EvaluationBatchService batchService)
        {
            Context = context;
            Clock = clock;
            RunService = runService;
            BatchService = batchService;
        }

        public HostDbContext Context { get; }
        public MutableClock Clock { get; }
        public EvaluationRunService RunService { get; }
        public EvaluationBatchService BatchService { get; }

        public static async Task<TestEnvironment> CreateAsync(int maxItems = 100)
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
                RuleSetJson());
            v1.Publish(clock.UtcNow, "seed");
            v1.Activate(clock.UtcNow, "seed");
            await publications.AddAsync(v1);
            await context.SaveChangesAsync();

            var evaluator = new ConditionEvaluator();
            var runtime = new ParamEngineRuntime(new ScopedRuleSetProvider(publications), evaluator);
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

            var store = new EvaluationRunStore(context);
            var runService = new EvaluationRunService(orchestrator, store, clock);
            var batchService = new EvaluationBatchService(
                runService,
                clock,
                new EvaluationBatchOptions { MaxItems = maxItems });

            return new TestEnvironment(context, clock, runService, batchService);
        }

        public ValueTask DisposeAsync() => Context.DisposeAsync();
    }

    private static string RuleSetJson()
        => "{\"version\":\"1.0.0\",\"schemaVersion\":\"1.0\",\"rules\":[" +
           "{\"ruleId\":\"R-MAIN\",\"priority\":10," +
           "\"condition\":{\"$type\":\"comparison\",\"left\":{\"$type\":\"field\",\"path\":\"Run\"},\"operator\":\"Equal\",\"right\":{\"$type\":\"literal\",\"value\":true}}," +
           "\"actions\":[{\"targetParameter\":\"ResultText\",\"value\":{\"$type\":\"literal\",\"value\":\"v1\"}}]}" +
           "]}";

    private sealed class MutableClock : IClock
    {
        public MutableClock(DateTime utcNow) => UtcNow = utcNow;
        public DateTime UtcNow { get; set; }
    }
}
