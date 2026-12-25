using OdmNx.ParamEngine.Application.Evaluation;
using OdmNx.ParamEngine.Core.Evaluation;
using OdmNx.ParamEngine.Core.Expressions;
using OdmNx.ParamEngine.Infrastructure.Adapters;
using Xunit;

namespace OdmNx.ParamEngine.Tests.Runtime;

public sealed class FixtureRuleSetTests
{
    /// <summary>
    /// 从测试输出目录读取示例规则集 JSON，验证多态反序列化和基线用例均能按预期命中。
    /// </summary>
    [Fact]
    public async Task SampleRuleSet_DeserializesAndMatchesBaselineCases()
    {
        var fixturePath = Path.Combine(
            AppContext.BaseDirectory,
            "fixtures",
            "sample-ruleset.v1.json");
        var provider = new JsonFileRuleSetProvider(fixturePath);
        var runtime = new ParamEngineRuntime(provider, new ConditionEvaluator());

        var synthetic = await runtime.EvaluateAsync(new ParamEvaluationRequest
        {
            TestItemId = "DIM_001",
            Conditions = new Dictionary<string, object?>
            {
                ["FiberDominantType"] = "Synthetic",
                ["FiberContent"] = new Dictionary<string, object?> { ["Polyester"] = 60 },
                ["BuyerSpecified"] = true,
                ["BuyerCode"] = "Mango"
            }
        });

        Assert.Equal("1.0.0", synthetic.RuleSetVersion);
        Assert.Equal("Synthetic", synthetic.Parameters["FiberType"]);
        Assert.Equal("Mango", synthetic.Parameters["BuyerCode"]);
        Assert.Equal(
            new[] { "R-FIBER-001", "R-BUYER-001" },
            synthetic.RuleTraces.Where(trace => trace.Matched).Select(trace => trace.RuleId).ToArray());

        var shrinkage = await runtime.EvaluateAsync(new ParamEvaluationRequest
        {
            Conditions = new Dictionary<string, object?>
            {
                ["FiberDominantType"] = "Cotton",
                ["Shrinkage"] = -2.5m
            }
        });

        Assert.Equal("Pass", shrinkage.Parameters["ShrinkageResult"]);
        Assert.Equal(
            new[] { "R-SHRINK-001" },
            shrinkage.RuleTraces.Where(trace => trace.Matched).Select(trace => trace.RuleId).ToArray());

        var fibreCount = await runtime.EvaluateAsync(new ParamEvaluationRequest
        {
            Conditions = new Dictionary<string, object?>
            {
                ["FiberDominantType"] = "Cotton",
                ["FiberList"] = new[] { "Cotton", "Wool" }
            }
        });

        Assert.Equal("Yes", fibreCount.Parameters["AnimalFibrePresent"]);
        Assert.Equal(
            new[] { "R-FIBER-COUNT-001" },
            fibreCount.RuleTraces.Where(trace => trace.Matched).Select(trace => trace.RuleId).ToArray());

        var missing = await runtime.EvaluateAsync(new ParamEvaluationRequest
        {
            Conditions = new Dictionary<string, object?>
            {
                ["BuyerSpecified"] = false
            }
        });

        Assert.Equal("Unknown", missing.Parameters["FiberType"]);
        Assert.Equal(
            new[] { "R-FALLBACK-001" },
            missing.RuleTraces.Where(trace => trace.Matched).Select(trace => trace.RuleId).ToArray());

        var ifCase = await runtime.EvaluateAsync(new ParamEvaluationRequest
        {
            Conditions = new Dictionary<string, object?>
            {
                ["FiberDominantType"] = "Cotton",
                ["FeatureMode"] = "if",
                ["Score"] = 85
            }
        });

        Assert.Equal("High", ifCase.Parameters["ModeLabel"]);
        Assert.Equal(
            new[] { "R-FEATURE-IF-001" },
            ifCase.RuleTraces.Where(trace => trace.Matched).Select(trace => trace.RuleId).ToArray());

        var betweenCase = await runtime.EvaluateAsync(new ParamEvaluationRequest
        {
            Conditions = new Dictionary<string, object?>
            {
                ["FiberDominantType"] = "Cotton",
                ["Moisture"] = 5,
                ["Temperature"] = 25.4m
            }
        });

        Assert.Equal("Normal", betweenCase.Parameters["MoistureBand"]);

        var dateCase = await runtime.EvaluateAsync(new ParamEvaluationRequest
        {
            Conditions = new Dictionary<string, object?>
            {
                ["FiberDominantType"] = "Cotton",
                ["BaseDate"] = "2026-01-01",
                ["ExpiryDate"] = "2026-01-20"
            }
        });

        Assert.Equal("2026-01-31", dateCase.Parameters["NextReview"]);

        var letCase = await runtime.EvaluateAsync(new ParamEvaluationRequest
        {
            Conditions = new Dictionary<string, object?>
            {
                ["FiberDominantType"] = "Cotton",
                ["LetScore"] = 60
            }
        });

        Assert.Equal("Pass", letCase.Parameters["ScoreBand"]);
        Assert.Equal(
            new[] { "R-FEATURE-LET-001" },
            letCase.RuleTraces.Where(trace => trace.Matched).Select(trace => trace.RuleId).ToArray());

        var collectionCase = await runtime.EvaluateAsync(new ParamEvaluationRequest
        {
            Conditions = new Dictionary<string, object?>
            {
                ["FiberDominantType"] = "Cotton",
                ["FeatureMode"] = "collections",
                ["Tags"] = new[] { "Cotton", "Wool", "skip", "Cotton" },
                ["Scores"] = new[] { 1, 2, 3 },
                ["StandardCode"] = "ISO 105-C06",
                ["TierCode"] = "A"
            }
        });

        Assert.Equal("Cotton,Wool", collectionCase.Parameters["FilteredJoin"]);
        Assert.Equal(4m, collectionCase.Parameters["MappedIndex"]);
        Assert.Equal("C06", collectionCase.Parameters["CodeExtract"]);
        Assert.Equal("Alpha", collectionCase.Parameters["SwitchLabel"]);
        Assert.Equal(
            new[] { "R-FEATURE-COLLECTION-001" },
            collectionCase.RuleTraces.Where(trace => trace.Matched).Select(trace => trace.RuleId).ToArray());
    }
}
