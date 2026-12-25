using OdmNx.ParamEngine.Core.Expressions;
using OdmNx.ParamEngine.Core.Explanation;
using Xunit;

namespace OdmNx.ParamEngine.Tests.Expressions;

public sealed class ExpressionDescriberTests
{
    /// <summary>构造字段引用表达式，便于测试用例书写。</summary>
    private static FieldExpression Field(string path) => new(path);

    /// <summary>构造字面量表达式，便于测试用例书写。</summary>
    private static LiteralExpression Literal(object? value) => new(value);

    /// <summary>验证比较、逻辑、区间、容差和大小写标记能生成稳定可读文本。</summary>
    [Fact]
    public void DescribeCondition_ProducesReadableText()
    {
        var condition = new AndNode(new ConditionNode[]
        {
            new ComparisonNode(Field("FiberDominantType"), ComparisonOperator.Equal, Literal("Synthetic")),
            new BetweenNode(Field("Moisture"), Literal(4), Literal(8), IncludeUpper: false),
            new ComparisonNode(Field("Code"), ComparisonOperator.Equal, Literal("abc"))
            {
                CaseSensitive = true
            },
            new ComparisonNode(Field("Temperature"), ComparisonOperator.Equal, Literal(25))
            {
                Tolerance = 0.5m
            }
        });

        var text = ExpressionDescriber.Describe(condition);

        Assert.Contains("FiberDominantType == \"Synthetic\"", text);
        Assert.Contains("(4 >= Moisture < 8)", text);
        Assert.Contains("Code == \"abc\" [case-sensitive]", text);
        Assert.Contains("Temperature == 25 ±0.5", text);
        Assert.Contains(" AND ", text);
    }

    /// <summary>验证值表达式（含 let/if/index/map/filter/switch/函数）描述不抛异常且包含关键结构。</summary>
    [Fact]
    public void DescribeValue_ProducesReadableText()
    {
        var value = new SwitchExpression(
            Field("TierCode"),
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
                            new FunctionExpression("upper", new ValueExpression[]
                            {
                                new IndexExpression(Field("Items"), Literal(0)),
                                new VariableExpression("item")
                            })),
                        Literal(",")
                    }))
            },
            Literal("Other"));

        var text = ExpressionDescriber.Describe(value);

        Assert.Contains("Switch(TierCode)", text);
        Assert.Contains("Filter(Items, item => item != \"skip\")", text);
        Assert.Contains("Map(Filter(Items, item => item != \"skip\"), item =>", text);
        Assert.Contains("upper(Items[0], item)", text);
        Assert.Contains("join(Map(Filter(", text);
        Assert.Contains("_ => \"Other\"", text);
    }

    /// <summary>验证缺失节点文本能安全输出 valueless 规则，不会抛异常。</summary>
    [Fact]
    public void Describe_HandlesNullChildrenSafely()
    {
        var text = ExpressionDescriber.Describe(new NotNode(null!));
        Assert.Equal("NOT(<null>)", text);
    }
}
