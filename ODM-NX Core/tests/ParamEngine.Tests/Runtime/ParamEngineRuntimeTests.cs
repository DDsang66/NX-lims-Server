using OdmNx.ParamEngine.Application.Contracts;
using OdmNx.ParamEngine.Application.Evaluation;
using OdmNx.ParamEngine.Core.Evaluation;
using OdmNx.ParamEngine.Core.Expressions;
using OdmNx.ParamEngine.Core.Ports;
using OdmNx.ParamEngine.Core.Validation;
using Xunit;

namespace OdmNx.ParamEngine.Tests.Runtime;

public sealed class ParamEngineRuntimeTests
{
    /// <summary>构造字段引用表达式，便于测试用例书写。</summary>
    private static FieldExpression Field(string path) => new(path);

    /// <summary>构造字面量表达式，便于测试用例书写。</summary>
    private static LiteralExpression Literal(object? value) => new(value);

    /// <summary>验证静态值动作和字段取值动作都写入结果参数，并生成对应 Trace。</summary>
    [Fact]
    public async Task Evaluate_AppliesStaticAndFieldActions_AndReturnsTraces()
    {
        var snapshot = new RuleSetSnapshot
        {
            Version = "test-1",
            Rules = new[]
            {
                new RuleDefinition
                {
                    RuleId = "R-1",
                    Priority = 10,
                    Condition = new ComparisonNode(
                        Field("FiberDominantType"),
                        ComparisonOperator.Equal,
                        Literal("Synthetic")),
                    Actions = new[]
                    {
                        new AssignAction
                        {
                            TargetParameter = "FiberType",
                            Value = Literal("Synthetic")
                        }
                    }
                },
                new RuleDefinition
                {
                    RuleId = "R-2",
                    Priority = 20,
                    Condition = new ComparisonNode(
                        Field("BuyerSpecified"),
                        ComparisonOperator.Equal,
                        Literal(true)),
                    Actions = new[]
                    {
                        new AssignAction
                        {
                            TargetParameter = "BuyerCode",
                            Value = Field("BuyerCode"),
                            IsRequired = true
                        }
                    }
                }
            }
        };

        var runtime = new ParamEngineRuntime(new FixedProvider(snapshot), new ConditionEvaluator());
        var result = await runtime.EvaluateAsync(new ParamEvaluationRequest
        {
            Conditions = new Dictionary<string, object?>
            {
                ["FiberDominantType"] = "Synthetic",
                ["BuyerSpecified"] = true,
                ["BuyerCode"] = "Mango"
            }
        });

        Assert.Equal("test-1", result.RuleSetVersion);
        Assert.Equal("Synthetic", result.Parameters["FiberType"]);
        Assert.Equal("Mango", result.Parameters["BuyerCode"]);
        Assert.Equal(2, result.RuleTraces.Count);
        Assert.All(result.RuleTraces, trace => Assert.True(trace.Matched));
    }

    /// <summary>验证 StopOnMatch 为 true 的规则命中后立即停止后续规则。</summary>
    [Fact]
    public async Task Evaluate_StopOnMatch_StopsAfterFirstMatch()
    {
        var snapshot = new RuleSetSnapshot
        {
            Version = "test-stop",
            Rules = new[]
            {
                new RuleDefinition
                {
                    RuleId = "R-1",
                    Priority = 10,
                    StopOnMatch = true,
                    Condition = new ExistsNode(Field("Input")),
                    Actions = new[] { new AssignAction { TargetParameter = "Value", Value = Literal("first") } }
                },
                new RuleDefinition
                {
                    RuleId = "R-2",
                    Priority = 20,
                    Condition = new ExistsNode(Field("Input")),
                    Actions = new[] { new AssignAction { TargetParameter = "Value", Value = Literal("second") } }
                }
            }
        };

        var runtime = new ParamEngineRuntime(new FixedProvider(snapshot), new ConditionEvaluator());
        var result = await runtime.EvaluateAsync(new ParamEvaluationRequest
        {
            Conditions = new Dictionary<string, object?> { ["Input"] = "x" }
        });

        Assert.Equal("first", result.Parameters["Value"]);
        Assert.Single(result.RuleTraces);
    }

    /// <summary>验证因字段缺失得到 Unknown 的规则不会执行动作，Trace 中会记录 Unknown 原因。</summary>
    [Fact]
    public async Task Evaluate_MissingConditionRule_RecordsUnknownTrace()
    {
        var snapshot = new RuleSetSnapshot
        {
            Version = "test-unknown",
            Rules = new[]
            {
                new RuleDefinition
                {
                    RuleId = "R-1",
                    Priority = 10,
                    Condition = new ComparisonNode(
                        Field("Missing"),
                        ComparisonOperator.Equal,
                        Literal("x")),
                    Actions = new[] { new AssignAction { TargetParameter = "Value", Value = Literal("never") } }
                }
            }
        };

        var runtime = new ParamEngineRuntime(new FixedProvider(snapshot), new ConditionEvaluator());
        var result = await runtime.EvaluateAsync(new ParamEvaluationRequest());

        Assert.DoesNotContain("Value", result.Parameters.Keys);
        var trace = Assert.Single(result.RuleTraces);
        Assert.Equal(TruthValue.Unknown, trace.ConditionResult);
        Assert.False(trace.Matched);
    }

    /// <summary>验证必填动作缺失时可回退默认值，无法回退时跳过并写入警告。</summary>
    [Fact]
    public async Task Evaluate_RequiredAction_UsesDefaultOrRecordsWarning()
    {
        var snapshot = new RuleSetSnapshot
        {
            Version = "test-actions",
            Rules = new[]
            {
                new RuleDefinition
                {
                    RuleId = "R-1",
                    Priority = 10,
                    Condition = new ExistsNode(Field("Input")),
                    Actions = new[]
                    {
                        new AssignAction
                        {
                            TargetParameter = "RequiredMissing",
                            Value = Field("Absent"),
                            IsRequired = true
                        },
                        new AssignAction
                        {
                            TargetParameter = "Fallback",
                            Value = Field("Absent"),
                            IsRequired = true,
                            DefaultValue = 5
                        }
                    }
                }
            }
        };

        var runtime = new ParamEngineRuntime(new FixedProvider(snapshot), new ConditionEvaluator());
        var result = await runtime.EvaluateAsync(new ParamEvaluationRequest
        {
            Conditions = new Dictionary<string, object?> { ["Input"] = "x" }
        });

        Assert.DoesNotContain("RequiredMissing", result.Parameters.Keys);
        Assert.Equal(5, result.Parameters["Fallback"]);
        var trace = Assert.Single(result.RuleTraces);
        Assert.Single(trace.Warnings);
    }

    /// <summary>验证同一规则内后续动作可以引用前面动作写入的参数，但规则间不回流。</summary>
    [Fact]
    public async Task Evaluate_ActionsWithinRule_SeePreviousAssignedParameters()
    {
        var snapshot = new RuleSetSnapshot
        {
            Version = "test-action-chain",
            Rules = new[]
            {
                new RuleDefinition
                {
                    RuleId = "R-1",
                    Priority = 10,
                    Condition = new ExistsNode(Field("Input")),
                    Actions = new[]
                    {
                        new AssignAction
                        {
                            TargetParameter = "Base",
                            Value = Literal(10)
                        },
                        new AssignAction
                        {
                            TargetParameter = "Doubled",
                            Value = new ArithmeticExpression(
                                ArithmeticOperator.Multiply,
                                Field("Base"),
                                Literal(2))
                        }
                    }
                },
                new RuleDefinition
                {
                    RuleId = "R-2",
                    Priority = 20,
                    Condition = new ExistsNode(Field("Doubled")),
                    Actions = new[] { new AssignAction { TargetParameter = "SeenByLaterRule", Value = Literal("yes") } }
                }
            }
        };

        var runtime = new ParamEngineRuntime(new FixedProvider(snapshot), new ConditionEvaluator());
        var result = await runtime.EvaluateAsync(new ParamEvaluationRequest
        {
            Conditions = new Dictionary<string, object?> { ["Input"] = "x" }
        });

        Assert.Equal(10, result.Parameters["Base"]);
        Assert.Equal(20m, result.Parameters["Doubled"]);
        Assert.DoesNotContain("SeenByLaterRule", result.Parameters.Keys);
    }

    /// <summary>验证 TraceLevel=None 时不返回规则 Trace，但参数结果与默认 Trace 级别一致。</summary>
    [Fact]
    public async Task Evaluate_TraceLevelNone_ReturnsSameParametersWithoutTraces()
    {
        var snapshot = new RuleSetSnapshot
        {
            Version = "test-trace",
            Rules = new[]
            {
                new RuleDefinition
                {
                    RuleId = "R-1",
                    Priority = 10,
                    Condition = new ExistsNode(Field("Input")),
                    Actions = new[] { new AssignAction { TargetParameter = "Out", Value = Literal("ok") } }
                }
            }
        };

        var runtime = new ParamEngineRuntime(new FixedProvider(snapshot), new ConditionEvaluator());
        var withTraces = await runtime.EvaluateAsync(new ParamEvaluationRequest
        {
            Conditions = new Dictionary<string, object?> { ["Input"] = "x" }
        });
        var withoutTraces = await runtime.EvaluateAsync(new ParamEvaluationRequest
        {
            Conditions = new Dictionary<string, object?> { ["Input"] = "x" },
            TraceLevel = EvaluationTraceLevel.None
        });

        Assert.Equal("ok", withTraces.Parameters["Out"]);
        Assert.Equal("ok", withoutTraces.Parameters["Out"]);
        Assert.NotEmpty(withTraces.RuleTraces);
        Assert.Empty(withoutTraces.RuleTraces);
        Assert.Equal(RuleMatchReasonCodes.Matched, withTraces.RuleTraces[0].ReasonCode);
    }

    /// <summary>验证找不到规则集时抛出 RuleSetNotFoundException（仍是 InvalidOperationException 的派生类型）。</summary>
    [Fact]
    public async Task Evaluate_MissingRuleSet_ThrowsRuleSetNotFoundException()
    {
        var runtime = new ParamEngineRuntime(new NullProvider(), new ConditionEvaluator());

        var exception = await Assert.ThrowsAsync<RuleSetNotFoundException>(
            () => runtime.EvaluateAsync(new ParamEvaluationRequest { RuleSetVersion = "missing" }));

        Assert.Equal("missing", exception.RequestedVersion);
    }

    /// <summary>验证规则集静态校验失败时运行时拒绝求值并抛出 RuleSetValidationException。</summary>
    [Fact]
    public async Task Evaluate_InvalidRuleSet_ThrowsValidationException()
    {
        var snapshot = new RuleSetSnapshot
        {
            Version = "test-invalid",
            Rules = new[]
            {
                new RuleDefinition
                {
                    RuleId = "R-1",
                    Priority = 10,
                    Condition = new ComparisonNode(
                        Field("Input"),
                        ComparisonOperator.Equal,
                        new FunctionExpression("unknownFunction", Array.Empty<ValueExpression>())),
                    Actions = new[] { new AssignAction { TargetParameter = "Value", Value = Literal("x") } }
                }
            }
        };

        var runtime = new ParamEngineRuntime(new FixedProvider(snapshot), new ConditionEvaluator());

        var exception = await Assert.ThrowsAsync<RuleSetValidationException>(
            () => runtime.EvaluateAsync(new ParamEvaluationRequest()));

        Assert.Contains(exception.Result.Issues, issue => issue.Code == "function.unknown");
    }

    /// <summary>
    /// 测试用规则集提供者：始终返回同一个内存快照，隔离文件/数据库依赖。
    /// </summary>
    private sealed class FixedProvider : IParamRuleSetProvider
    {
        private readonly RuleSetSnapshot _snapshot;

        /// <summary>保存测试传入的规则集快照。</summary>
        public FixedProvider(RuleSetSnapshot snapshot)
        {
            _snapshot = snapshot;
        }

        /// <summary>忽略版本参数，直接返回固定快照。</summary>
        public Task<RuleSetSnapshot?> GetAsync(string? version, CancellationToken cancellationToken = default)
            => Task.FromResult<RuleSetSnapshot?>(_snapshot);
    }

    /// <summary>测试用空提供者：模拟找不到规则集的情况。</summary>
    private sealed class NullProvider : IParamRuleSetProvider
    {
        /// <summary>始终返回 null。</summary>
        public Task<RuleSetSnapshot?> GetAsync(string? version, CancellationToken cancellationToken = default)
            => Task.FromResult<RuleSetSnapshot?>(null);
    }
}
