using OdmNx.ParamEngine.Core.Evaluation;
using OdmNx.ParamEngine.Core.Expressions;
using OdmNx.ParamEngine.Core.Validation;
using Xunit;

namespace OdmNx.ParamEngine.Tests.Validation;

public sealed class RuleSetValidatorTests
{
    /// <summary>构造字段引用表达式，便于测试用例书写。</summary>
    private static FieldExpression Field(string path) => new(path);

    /// <summary>构造字面量表达式，便于测试用例书写。</summary>
    private static LiteralExpression Literal(object? value) => new(value);

    /// <summary>构造仅包含单条规则的有效规则集。</summary>
    private static RuleSetSnapshot SingleRule(ConditionNode condition, AssignAction? action = null)
        => new()
        {
            Version = "test",
            Rules = new[]
            {
                new RuleDefinition
                {
                    RuleId = "R-1",
                    Priority = 10,
                    Condition = condition,
                    Actions = new[] { action ?? new AssignAction { TargetParameter = "Out", Value = Literal("ok") } }
                }
            }
        };

    /// <summary>验证包含新节点的合法规则集可以通过静态校验。</summary>
    [Fact]
    public void ValidRuleSet_Passes()
    {
        var condition = new LetNode(
            "threshold",
            Literal(10),
            new BetweenNode(
                Field("Score"),
                new VariableExpression("threshold"),
                Literal(100),
                IncludeUpper: true));

        var action = new AssignAction
        {
            TargetParameter = "Label",
            Value = new IfExpression(
                new ComparisonNode(Field("Score"), ComparisonOperator.GreaterThan, Literal(50)),
                new FunctionExpression("concat", new ValueExpression[] { Literal("H"), Literal("igh") }),
                Literal("Low"))
        };

        var result = RuleSetValidator.Default.Validate(SingleRule(condition, action));

        Assert.True(result.IsValid, string.Join("; ", result.Issues.Select(issue => issue.Message)));
    }

    /// <summary>验证未知函数和参数个数错误会被静态校验发现，并附带规则 Id 与 AST 路径。</summary>
    [Fact]
    public void UnknownFunctionAndWrongArity_AreReported()
    {
        var condition = new ComparisonNode(
            new FunctionExpression("abs", new ValueExpression[] { Literal(1), Literal(2) }),
            ComparisonOperator.Equal,
            new FunctionExpression("notAFunction", Array.Empty<ValueExpression>()));

        var result = RuleSetValidator.Default.Validate(SingleRule(condition));

        Assert.False(result.IsValid);
        Assert.Contains(result.Issues, issue => issue.Code == "function.arity" && issue.RuleId == "R-1");
        Assert.Contains(result.Issues, issue => issue.Code == "function.unknown" && issue.RuleId == "R-1");
        Assert.All(result.Issues, issue => Assert.False(string.IsNullOrEmpty(issue.Path)));
    }

    /// <summary>验证未被量词或 let 绑定的变量会被报告，而声明在作用域内的变量可以通过。</summary>
    [Fact]
    public void UnboundVariable_IsReported()
    {
        var unbound = new ComparisonNode(
            new VariableExpression("item"),
            ComparisonOperator.Equal,
            Literal("x"));
        var invalid = RuleSetValidator.Default.Validate(SingleRule(unbound));
        Assert.Contains(invalid.Issues, issue => issue.Code == "variable.unbound");

        var bound = new AnyNode(
            Field("Items"),
            "item",
            new ComparisonNode(new VariableExpression("item"), ComparisonOperator.Equal, Literal("x")));
        var valid = RuleSetValidator.Default.Validate(SingleRule(bound));
        Assert.True(valid.IsValid, string.Join("; ", valid.Issues.Select(issue => issue.Message)));
    }

    /// <summary>验证标识、动作目标、重复 RuleId 与容差配置等结构问题都会被收集。</summary>
    [Fact]
    public void StructuralProblems_AreAllCollected()
    {
        var snapshot = new RuleSetSnapshot
        {
            Version = "",
            SchemaVersion = "9.9",
            Rules = new[]
            {
                new RuleDefinition
                {
                    RuleId = "R-1",
                    Priority = -1,
                    Condition = new AndNode(Array.Empty<ConditionNode>()),
                    Actions = new[]
                    {
                        new AssignAction
                        {
                            TargetParameter = " ",
                            Value = Literal(1)
                        }
                    }
                },
                new RuleDefinition
                {
                    RuleId = "R-1",
                    Priority = 1,
                    Condition = new ComparisonNode(Field("X"), ComparisonOperator.Equal, Literal(1))
                    {
                        Tolerance = -0.5m
                    }
                },
                new RuleDefinition
                {
                    RuleId = "R-2",
                    Priority = 2,
                    Condition = new ComparisonNode(Field("X"), ComparisonOperator.GreaterThan, Literal(1))
                    {
                        Tolerance = 0.5m
                    }
                }
            }
        };

        var result = RuleSetValidator.Default.Validate(snapshot);

        Assert.False(result.IsValid);
        Assert.Contains(result.Issues, issue => issue.Code == "version.empty");
        Assert.Contains(result.Issues, issue => issue.Code == "schemaVersion.unsupported");
        Assert.Contains(result.Issues, issue => issue.Code == "rule.priority.negative");
        Assert.Contains(result.Issues, issue => issue.Code == "rule.id.duplicate");
        Assert.Contains(result.Issues, issue => issue.Code == "condition.children.empty");
        Assert.Contains(result.Issues, issue => issue.Code == "action.target.empty");
        Assert.Contains(result.Issues, issue => issue.Code == "comparison.tolerance.negative");
        Assert.Contains(result.Issues, issue => issue.Code == "comparison.tolerance.unsupportedOperator");
    }

    /// <summary>验证集合/索引/分支节点的作用域校验与其他结构问题能被报告。</summary>
    [Fact]
    public void CollectionAndSwitchNodes_AreValidated()
    {
        var validAction = new AssignAction
        {
            TargetParameter = "Out",
            Value = new SwitchExpression(
                new IndexExpression(Field("Items"), Literal(0)),
                new[]
                {
                    new SwitchCase(
                        Literal("A"),
                        new FunctionExpression("join", new ValueExpression[]
                        {
                            new MapExpression(
                                new FilterExpression(
                                    Field("Items"),
                                    "item",
                                    new ComparisonNode(new VariableExpression("item"), ComparisonOperator.NotEqual, Literal("skip"))),
                                "item",
                                new FunctionExpression("upper", new ValueExpression[] { new VariableExpression("item") })),
                            Literal(",")
                        }))
                },
                Literal("Other"))
        };

        var invalidAction = new AssignAction
        {
            TargetParameter = "Bad",
            Value = new MapExpression(
                Field("Items"),
                "item",
                new VariableExpression("other"))
        };

        var snapshot = new RuleSetSnapshot
        {
            Version = "test",
            Rules = new[]
            {
                new RuleDefinition
                {
                    RuleId = "R-1",
                    Priority = 10,
                    Condition = new ExistsNode(Field("Items")),
                    Actions = new[] { validAction }
                }
            }
        };

        var validResult = RuleSetValidator.Default.Validate(snapshot);
        Assert.True(validResult.IsValid, string.Join("; ", validResult.Issues.Select(issue => issue.Message)));

        var invalidSnapshot = new RuleSetSnapshot
        {
            Version = "test",
            Rules = new[]
            {
                new RuleDefinition
                {
                    RuleId = "R-1",
                    Priority = 10,
                    Condition = new ExistsNode(Field("Items")),
                    Actions = new[] { invalidAction }
                }
            }
        };

        var invalidResult = RuleSetValidator.Default.Validate(invalidSnapshot);
        Assert.Contains(invalidResult.Issues, issue => issue.Code == "variable.unbound");
    }

    /// <summary>验证超过深度或节点上限的表达式会被限制，避免异常规则拖垮求值器。</summary>
    [Fact]
    public void DepthAndNodeLimits_AreEnforced()
    {
        ConditionNode deep = new ExistsNode(Field("X"));
        for (var i = 0; i < 10; i++)
            deep = new NotNode(deep);

        var depthValidator = new RuleSetValidator(new RuleSetValidationOptions { MaxDepth = 5, MaxNodesPerRule = 100 });
        var depthResult = depthValidator.Validate(SingleRule(deep));
        Assert.Contains(depthResult.Issues, issue => issue.Code == "limit.depth");

        var nodeValidator = new RuleSetValidator(new RuleSetValidationOptions { MaxDepth = 100, MaxNodesPerRule = 4 });
        var nodeResult = nodeValidator.Validate(SingleRule(deep));
        Assert.Contains(nodeResult.Issues, issue => issue.Code == "limit.nodes");
    }
}
