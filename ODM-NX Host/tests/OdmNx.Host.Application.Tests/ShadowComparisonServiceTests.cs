using OdmNx.Host.Application.Contracts;
using OdmNx.Host.Application.Exchange;
using OdmNx.Host.Application.Interfaces;
using OdmNx.Host.Application.Services;
using Xunit;

namespace OdmNx.Host.Application.Tests;

public sealed class ShadowComparisonServiceTests
{
    [Fact]
    public async Task EqualParametersWithinTolerance_MatchWithoutDifferences()
    {
        var service = new ShadowComparisonService(new FixedClock(new DateTime(2026, 12, 26, 11, 0, 0, DateTimeKind.Utc)));
        var result = await service.CompareAsync(new ShadowComparisonRequest
        {
            ScenarioId = "PILLING-WOVEN",
            LegacyParameters = new Dictionary<string, object?>
            {
                ["PillingCycle"] = 2000,
                ["Mode"] = "Original-Sample Mode"
            },
            NewResult = new EvaluationExchangeResultV1
            {
                TestItemId = "PFO_008",
                ExternalReference = "DEMO-1",
                Parameters = new Dictionary<string, object?>
                {
                    ["PillingCycle"] = 2000.00005m,
                    ["Mode"] = "Original-Sample Mode"
                }
            }
        });

        Assert.True(result.IsSuccess, result.Error?.Message);
        var report = result.Value!;
        Assert.Equal(2, report.ComparedParameterCount);
        Assert.Equal(2, report.MatchedParameterCount);
        Assert.Empty(report.Differences);
        Assert.False(report.HasBlockingDifferences);
        Assert.Equal("PFO_008", report.TestItemId);
    }

    [Fact]
    public async Task DifferencesAreClassified_AndOverridesApply()
    {
        var service = new ShadowComparisonService(new FixedClock(new DateTime(2026, 12, 26, 11, 30, 0, DateTimeKind.Utc)));
        var newResult = new EvaluationExchangeResultV1
        {
            TestItemId = "PFO_008",
            Parameters = new Dictionary<string, object?>
            {
                ["PillingCycle"] = 10800,
                ["Mode"] = "Original-Sample Mode",
                ["FiberContent"] = "N/A"
            },
            ParameterResolutions = new[]
            {
                new EvaluationExchangeParameterResolutionV1(
                    "PillingCycle",
                    10800,
                    "StandardFamily:ISO-12945@1.0.0",
                    null,
                    "ISO-12945",
                    "StandardFamily:ISO-12945@1.0.0",
                    false,
                    true,
                    null,
                    10,
                    true)
            }
        };

        var result = await service.CompareAsync(new ShadowComparisonRequest
        {
            ScenarioId = "PILLING-KNIT",
            LegacyParameters = new Dictionary<string, object?>
            {
                ["PillingCycle"] = 2000,
                ["Mode"] = "Original-Sample Mode",
                ["LegacyOnly"] = 42
            },
            LegacySourceHints = new Dictionary<string, string?>
            {
                ["PillingCycle"] = "Legacy:BuyerFormula"
            },
            NewResult = newResult
        });

        Assert.True(result.IsSuccess, result.Error?.Message);
        var report = result.Value!;
        Assert.Equal(4, report.ComparedParameterCount);
        Assert.Equal(1, report.MatchedParameterCount);
        Assert.Contains(report.Differences, item =>
            item.Scope == "Parameters" &&
            item.Key == "PillingCycle" &&
            item.Classification == ShadowDifferenceCategory.SemanticsToConfirm);
        Assert.Contains(report.Differences, item =>
            item.Scope == "Parameters" &&
            item.Key == "FiberContent" &&
            item.Classification == ShadowDifferenceCategory.ExpectedDesignDifference);
        Assert.Contains(report.Differences, item =>
            item.Scope == "Parameters" &&
            item.Key == "LegacyOnly" &&
            item.Message.Contains("only in legacy", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(report.Differences, item =>
            item.Scope == "ParameterSources" &&
            item.Key == "PillingCycle" &&
            item.LegacyValue == "Legacy:BuyerFormula" &&
            item.NewValue == "StandardFamily:ISO-12945@1.0.0");
        Assert.True(report.HasBlockingDifferences);

        var expectedOnly = await service.CompareAsync(new ShadowComparisonRequest
        {
            ScenarioId = "PILLING-KNIT",
            LegacyParameters = new Dictionary<string, object?>
            {
                ["FiberContent"] = "Polyester"
            },
            NewResult = new EvaluationExchangeResultV1
            {
                TestItemId = "PFO_008",
                Parameters = new Dictionary<string, object?>
                {
                    ["FiberContent"] = "N/A"
                }
            }
        });
        Assert.True(expectedOnly.IsSuccess);
        Assert.All(expectedOnly.Value!.Differences, item =>
            Assert.Equal(ShadowDifferenceCategory.ExpectedDesignDifference, item.Classification));
        Assert.False(expectedOnly.Value.HasBlockingDifferences);

        var overridden = await service.CompareAsync(new ShadowComparisonRequest
        {
            ScenarioId = "PILLING-KNIT",
            LegacyParameters = new Dictionary<string, object?> { ["PillingCycle"] = 2000 },
            NewResult = new EvaluationExchangeResultV1
            {
                TestItemId = "PFO_008",
                Parameters = new Dictionary<string, object?> { ["PillingCycle"] = 10800 }
            },
            CategoryOverrides = new Dictionary<string, ShadowDifferenceCategory>
            {
                ["pillingcycle"] = ShadowDifferenceCategory.ExpectedDesignDifference
            }
        });
        Assert.True(overridden.IsSuccess);
        var single = Assert.Single(overridden.Value!.Differences);
        Assert.Equal(ShadowDifferenceCategory.ExpectedDesignDifference, single.Classification);
    }

    [Fact]
    public async Task InvalidRequest_ReturnsInvalidRequest()
    {
        var service = new ShadowComparisonService(new FixedClock(DateTime.UtcNow));
        var result = await service.CompareAsync(new ShadowComparisonRequest
        {
            NewResult = null!
        });
        Assert.True(result.IsFailure);
        Assert.Equal(HostErrorCodes.InvalidRequest, result.Error!.Code);
    }

    private sealed class FixedClock : IClock
    {
        public FixedClock(DateTime utcNow) => UtcNow = utcNow;
        public DateTime UtcNow { get; }
    }
}
