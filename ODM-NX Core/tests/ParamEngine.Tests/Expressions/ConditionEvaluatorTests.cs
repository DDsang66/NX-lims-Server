using OdmNx.ParamEngine.Core.Evaluation;
using OdmNx.ParamEngine.Core.Expressions;
using Xunit;

namespace OdmNx.ParamEngine.Tests.Expressions;

public sealed class ConditionEvaluatorTests
{
    private readonly ConditionEvaluator _evaluator = new();

    /// <summary>构造字段引用表达式，便于测试用例书写。</summary>
    private static FieldExpression Field(string path) => new(path);

    /// <summary>构造字面量表达式，便于测试用例书写。</summary>
    private static LiteralExpression Literal(object? value) => new(value);

    /// <summary>验证字段缺失时比较条件返回 Unknown，而不是静默的 False。</summary>
    [Fact]
    public void MissingField_ProducesUnknown()
    {
        var context = new ConditionContext(new Dictionary<string, object?>());
        var node = new ComparisonNode(
            Field("FiberDominantType"),
            ComparisonOperator.Equal,
            Literal("Synthetic"));

        var result = _evaluator.Evaluate(node, context);

        Assert.Equal(TruthValue.Unknown, result);
    }

    /// <summary>验证点号路径可以读取嵌套对象并进行数值比较。</summary>
    [Fact]
    public void NestedField_NumericComparison_Works()
    {
        var context = new ConditionContext(new Dictionary<string, object?>
        {
            ["FiberContent"] = new Dictionary<string, object?>
            {
                ["Polyester"] = 60
            }
        });

        var node = new ComparisonNode(
            Field("FiberContent.Polyester"),
            ComparisonOperator.GreaterThanOrEqual,
            Literal(50));

        Assert.Equal(TruthValue.True, _evaluator.Evaluate(node, context));
    }

    /// <summary>验证比较节点左右两侧都可以是字段引用。</summary>
    [Fact]
    public void FieldToFieldComparison_Works()
    {
        var context = new ConditionContext(new Dictionary<string, object?>
        {
            ["After"] = 120,
            ["Before"] = 100
        });

        var node = new ComparisonNode(
            Field("After"),
            ComparisonOperator.GreaterThan,
            Field("Before"));

        Assert.Equal(TruthValue.True, _evaluator.Evaluate(node, context));
    }

    /// <summary>验证 And 遇到 False 和 Unknown 时返回 False。</summary>
    [Fact]
    public void And_WithFalseAndUnknown_IsFalse()
    {
        var context = ConditionContext.Empty;

        var node = new AndNode(new ConditionNode[]
        {
            new ExistsNode(Field("Missing")),
            new ComparisonNode(Field("AlsoMissing"), ComparisonOperator.Equal, Literal("x"))
        });

        Assert.Equal(TruthValue.False, _evaluator.Evaluate(node, context));
    }

    /// <summary>验证 Or 遇到 True 和 Unknown 时返回 True。</summary>
    [Fact]
    public void Or_WithTrueAndUnknown_IsTrue()
    {
        var context = new ConditionContext(new Dictionary<string, object?>
        {
            ["BuyerSpecified"] = true
        });

        var node = new OrNode(new ConditionNode[]
        {
            new ExistsNode(Field("BuyerSpecified")),
            new ComparisonNode(Field("Missing"), ComparisonOperator.Equal, Literal("x"))
        });

        Assert.Equal(TruthValue.True, _evaluator.Evaluate(node, context));
    }

    /// <summary>验证 Not(Unknown) 仍然保持 Unknown。</summary>
    [Fact]
    public void NotUnknown_StaysUnknown()
    {
        var context = ConditionContext.Empty;
        var node = new NotNode(new ComparisonNode(
            Field("Missing"),
            ComparisonOperator.Equal,
            Literal("x")));

        Assert.Equal(TruthValue.Unknown, _evaluator.Evaluate(node, context));
    }

    /// <summary>验证 Missing / Null / Empty / Exists 四个空值谓词的语义差异。</summary>
    [Fact]
    public void MissingAndNullAndEmpty_AreDistinguished()
    {
        var context = new ConditionContext(new Dictionary<string, object?>
        {
            ["NullValue"] = null,
            ["EmptyString"] = "   "
        });

        Assert.Equal(TruthValue.True, _evaluator.Evaluate(new IsMissingNode(Field("Absent")), context));
        Assert.Equal(TruthValue.False, _evaluator.Evaluate(new IsMissingNode(Field("NullValue")), context));
        Assert.Equal(TruthValue.True, _evaluator.Evaluate(new IsNullNode(Field("NullValue")), context));
        Assert.Equal(TruthValue.False, _evaluator.Evaluate(new IsNullNode(Field("Absent")), context));
        Assert.Equal(TruthValue.True, _evaluator.Evaluate(new IsEmptyNode(Field("EmptyString")), context));
        Assert.Equal(TruthValue.False, _evaluator.Evaluate(new IsEmptyNode(Field("Absent")), context));
        Assert.Equal(TruthValue.False, _evaluator.Evaluate(new ExistsNode(Field("NullValue")), context));
        Assert.Equal(TruthValue.True, _evaluator.Evaluate(new ExistsNode(Field("EmptyString")), context));
    }

    /// <summary>验证函数表达式与算术表达式可以出现在比较节点的左右两侧。</summary>
    [Fact]
    public void FunctionAndArithmetic_WorkInsideComparisons()
    {
        var context = new ConditionContext(new Dictionary<string, object?>
        {
            ["Shrinkage"] = -2.5m,
            ["A"] = 4,
            ["B"] = 7
        });

        var absNode = new ComparisonNode(
            new FunctionExpression("abs", new ValueExpression[] { Field("Shrinkage") }),
            ComparisonOperator.LessThanOrEqual,
            Literal(3));
        Assert.Equal(TruthValue.True, _evaluator.Evaluate(absNode, context));

        var arithmeticNode = new ComparisonNode(
            new ArithmeticExpression(ArithmeticOperator.Add, Field("A"), Field("B")),
            ComparisonOperator.Equal,
            Literal(11));
        Assert.Equal(TruthValue.True, _evaluator.Evaluate(arithmeticNode, context));
    }

    /// <summary>验证 Contains 与 Regex 字符串操作符（大小写不敏感）。</summary>
    [Fact]
    public void StringOperators_AndRegex_Work()
    {
        var context = new ConditionContext(new Dictionary<string, object?>
        {
            ["Standard"] = "ISO 105-C06"
        });

        Assert.Equal(
            TruthValue.True,
            _evaluator.Evaluate(
                new ComparisonNode(Field("Standard"), ComparisonOperator.Contains, Literal("105-c06")),
                context));
        Assert.Equal(
            TruthValue.True,
            _evaluator.Evaluate(
                new ComparisonNode(Field("Standard"), ComparisonOperator.Regex, Literal(@"^ISO\s+\d+")),
                context));
    }

    /// <summary>验证 Any / All / Count 量词对集合与局部变量 item 的求值。</summary>
    [Fact]
    public void QuantifiersAndCount_WorkOverCollections()
    {
        var context = new ConditionContext(new Dictionary<string, object?>
        {
            ["FiberList"] = new[] { "Cotton", "Wool" }
        });

        var itemInAnimalFibres = new InNode(
            new VariableExpression("item"),
            new ValueExpression[] { Literal("Wool"), Literal("Cashmere") });

        Assert.Equal(
            TruthValue.True,
            _evaluator.Evaluate(
                new AnyNode(Field("FiberList"), "item", itemInAnimalFibres),
                context));

        Assert.Equal(
            TruthValue.False,
            _evaluator.Evaluate(
                new AllNode(Field("FiberList"), "item", itemInAnimalFibres),
                context));

        var count = new CountExpression(
            Field("FiberList"),
            "item",
            itemInAnimalFibres);
        Assert.Equal(
            TruthValue.True,
            _evaluator.Evaluate(
                new ComparisonNode(count, ComparisonOperator.Equal, Literal(1)),
                context));
    }

    /// <summary>
    /// 验证条件取值表达式与值层 let 绑定：True 走 Then、False 走 Else、条件 Unknown 返回 Unknown；
    /// 绑定变量可在主体中复用。
    /// </summary>
    [Fact]
    public void IfExpression_And_LetExpression_Work()
    {
        var context = new ConditionContext(new Dictionary<string, object?>
        {
            ["Score"] = 85
        });

        var ifExpression = new IfExpression(
            new ComparisonNode(Field("Score"), ComparisonOperator.GreaterThanOrEqual, Literal(80)),
            Literal("High"),
            Literal("Low"));

        Assert.Equal("High", _evaluator.EvaluateValue(ifExpression, context).Value);

        var letExpression = new LetExpression(
            "label",
            ifExpression,
            new FunctionExpression("concat", new ValueExpression[]
            {
                new VariableExpression("label"),
                Literal("!")
            }));

        Assert.Equal("High!", _evaluator.EvaluateValue(letExpression, context).Value);

        var unknownIf = new IfExpression(
            new ComparisonNode(Field("Missing"), ComparisonOperator.Equal, Literal(1)),
            Literal("yes"),
            Literal("no"));
        Assert.Equal(EvaluationValueState.Unknown, _evaluator.EvaluateValue(unknownIf, context).State);

        var lowContext = new ConditionContext(new Dictionary<string, object?>
        {
            ["Score"] = 10
        });
        Assert.Equal("Low", _evaluator.EvaluateValue(ifExpression, lowContext).Value);
    }

    /// <summary>
    /// 验证条件层 let 节点把值表达式绑定为变量，供主体条件中的 VariableExpression 引用。
    /// </summary>
    [Fact]
    public void LetNode_BindsVariableForConditionBody()
    {
        var context = new ConditionContext(new Dictionary<string, object?>
        {
            ["Limit"] = 10,
            ["Actual"] = 12
        });

        var node = new LetNode(
            "threshold",
            new ArithmeticExpression(ArithmeticOperator.Add, Field("Limit"), Literal(2)),
            new ComparisonNode(
                new VariableExpression("threshold"),
                ComparisonOperator.LessThanOrEqual,
                Field("Actual")));

        Assert.Equal(TruthValue.True, _evaluator.Evaluate(node, context));
    }

    /// <summary>
    /// 验证区间条件的开闭边界：默认两端包含，IncludeUpper=false 时上界不包含，缺失操作数返回 Unknown。
    /// </summary>
    [Fact]
    public void BetweenNode_RespectsBoundaryFlags()
    {
        var context = new ConditionContext(new Dictionary<string, object?>
        {
            ["Moisture"] = 8m
        });

        var inclusive = new BetweenNode(Field("Moisture"), Literal(4m), Literal(8m));
        Assert.Equal(TruthValue.True, _evaluator.Evaluate(inclusive, context));

        var exclusiveUpper = new BetweenNode(Field("Moisture"), Literal(4m), Literal(8m), IncludeUpper: false);
        Assert.Equal(TruthValue.False, _evaluator.Evaluate(exclusiveUpper, context));

        var missing = new BetweenNode(Field("Absent"), Literal(0), Literal(10));
        Assert.Equal(TruthValue.Unknown, _evaluator.Evaluate(missing, context));
    }

    /// <summary>
    /// 验证比较容差只作用于数值 Equal/NotEqual，容差内视为相等，非数值或非法操作符返回 Unknown。
    /// </summary>
    [Fact]
    public void ComparisonTolerance_WorksForNumericEqualAndNotEqual()
    {
        var context = new ConditionContext(new Dictionary<string, object?>
        {
            ["Measured"] = 10.4m,
            ["Text"] = "abc"
        });

        var equalWithin = new ComparisonNode(Field("Measured"), ComparisonOperator.Equal, Literal(10m))
        {
            Tolerance = 0.5m
        };
        Assert.Equal(TruthValue.True, _evaluator.Evaluate(equalWithin, context));

        var equalOutside = new ComparisonNode(Field("Measured"), ComparisonOperator.Equal, Literal(10m))
        {
            Tolerance = 0.1m
        };
        Assert.Equal(TruthValue.False, _evaluator.Evaluate(equalOutside, context));

        var notEqualWithin = new ComparisonNode(Field("Measured"), ComparisonOperator.Equal, Literal(10m))
        {
            Tolerance = -1m
        };
        Assert.Equal(TruthValue.Unknown, _evaluator.Evaluate(notEqualWithin, context));

        var unsupported = new ComparisonNode(Field("Measured"), ComparisonOperator.GreaterThan, Literal(10m))
        {
            Tolerance = 0.5m
        };
        Assert.Equal(TruthValue.Unknown, _evaluator.Evaluate(unsupported, context));
    }

    /// <summary>
    /// 验证数值聚合函数与字符串函数：sum/min/max/avg、floor/ceiling、concat/replace。
    /// </summary>
    [Fact]
    public void NumericAndStringFunctions_Work()
    {
        var context = new ConditionContext(new Dictionary<string, object?>
        {
            ["Numbers"] = new[] { 1m, 2m, 4m },
            ["Value"] = 2.6m,
            ["Text"] = "ISO 105-C06"
        });

        Assert.Equal(7m, _evaluator.EvaluateValue(
            new FunctionExpression("sum", new ValueExpression[] { Field("Numbers") }), context).Value);
        Assert.Equal(1m, _evaluator.EvaluateValue(
            new FunctionExpression("min", new ValueExpression[] { Field("Numbers") }), context).Value);
        Assert.Equal(4m, _evaluator.EvaluateValue(
            new FunctionExpression("max", new ValueExpression[] { Literal(1), Literal(4), Literal(2) }), context).Value);
        Assert.Equal(7m / 3m, _evaluator.EvaluateValue(
            new FunctionExpression("avg", new ValueExpression[] { Field("Numbers") }), context).Value);
        Assert.Equal(2m, _evaluator.EvaluateValue(
            new FunctionExpression("floor", new ValueExpression[] { Field("Value") }), context).Value);
        Assert.Equal(3m, _evaluator.EvaluateValue(
            new FunctionExpression("ceiling", new ValueExpression[] { Field("Value") }), context).Value);

        Assert.Equal("ISO 105-C06-x", _evaluator.EvaluateValue(
            new FunctionExpression("concat", new ValueExpression[]
            {
                Field("Text"),
                Literal("-"),
                Literal("x")
            }), context).Value);
        Assert.Equal("ISO 999-C06", _evaluator.EvaluateValue(
            new FunctionExpression("replace", new ValueExpression[]
            {
                Field("Text"),
                Literal("105"),
                Literal("999")
            }), context).Value);
    }

    /// <summary>
    /// 验证日期函数：todate、dateadd、datediff（日/月）、datepart、formatdate 及确定性拒绝 now/today。
    /// </summary>
    [Fact]
    public void DateFunctions_Work()
    {
        var context = new ConditionContext(new Dictionary<string, object?>
        {
            ["BaseDate"] = "2026-01-01",
            ["ExpiryDate"] = "2026-01-20"
        });

        Assert.Equal(
            new DateTime(2026, 1, 1),
            _evaluator.EvaluateValue(
                new FunctionExpression("todate", new ValueExpression[] { Field("BaseDate") }),
                context).Value);

        Assert.Equal(
            new DateTime(2026, 1, 31),
            _evaluator.EvaluateValue(
                new FunctionExpression("dateadd", new ValueExpression[]
                {
                    Field("BaseDate"),
                    Literal(30),
                    Literal("days")
                }), context).Value);

        Assert.Equal(
            19m,
            _evaluator.EvaluateValue(
                new FunctionExpression("datediff", new ValueExpression[]
                {
                    Field("ExpiryDate"),
                    Field("BaseDate"),
                    Literal("days")
                }), context).Value);

        Assert.Equal(
            0,
            _evaluator.EvaluateValue(
                new FunctionExpression("datediff", new ValueExpression[]
                {
                    Field("ExpiryDate"),
                    Field("BaseDate"),
                    Literal("months")
                }), context).Value);

        Assert.Equal(
            1,
            _evaluator.EvaluateValue(
                new FunctionExpression("datepart", new ValueExpression[]
                {
                    Field("ExpiryDate"),
                    Literal("month")
                }), context).Value);

        Assert.Equal(
            "2026-01-31",
            _evaluator.EvaluateValue(
                new FunctionExpression("formatdate", new ValueExpression[]
                {
                    new FunctionExpression("dateadd", new ValueExpression[]
                    {
                        Field("BaseDate"),
                        Literal(30),
                        Literal("days")
                    }),
                    Literal("yyyy-MM-dd")
                }), context).Value);

        Assert.Equal(
            EvaluationValueState.Failed,
            _evaluator.EvaluateValue(
                new FunctionExpression("now", Array.Empty<ValueExpression>()),
                context).State);
    }

    /// <summary>
    /// 验证集合与字典的深度相等语义：顺序、元素内容和键值都参与比较，不再退化为类型名比较。
    /// </summary>
    [Fact]
    public void CollectionAndDictionaryEquality_IsDeep()
    {
        Assert.True(ValueCoercion.ValuesEqual(
            new[] { "Cotton", "Wool" },
            new List<object?> { "Cotton", "Wool" }));
        Assert.False(ValueCoercion.ValuesEqual(new[] { "Cotton", "Wool" }, new[] { "Wool", "Cotton" }));
        Assert.True(ValueCoercion.ValuesEqual(
            new Dictionary<string, object?> { ["Name"] = "Mango", ["Score"] = 10 },
            new Dictionary<string, object?> { ["score"] = 10, ["name"] = "Mango" }));
        Assert.False(ValueCoercion.ValuesEqual(
            new Dictionary<string, object?> { ["Name"] = "Mango", ["Score"] = 10 },
            new Dictionary<string, object?> { ["score"] = 11, ["name"] = "Mango" }));
    }

    /// <summary>
    /// 验证 Contains 语义：集合按元素相等判断、字典按键判断、字符串按子串判断；
    /// StartsWith 对集合操作数返回 Unknown。
    /// </summary>
    [Fact]
    public void Contains_WorksForCollectionsAndDictionaries()
    {
        var context = new ConditionContext(new Dictionary<string, object?>
        {
            ["FiberList"] = new[] { "Cotton", "Wool" },
            ["Spec"] = new Dictionary<string, object?> { ["Code"] = "ISO" },
            ["Text"] = "ISO 105-C06"
        });

        Assert.Equal(
            TruthValue.True,
            _evaluator.Evaluate(
                new ComparisonNode(Field("FiberList"), ComparisonOperator.Contains, Literal("Wool")),
                context));
        Assert.Equal(
            TruthValue.False,
            _evaluator.Evaluate(
                new ComparisonNode(Field("FiberList"), ComparisonOperator.Contains, Literal("Silk")),
                context));
        Assert.Equal(
            TruthValue.True,
            _evaluator.Evaluate(
                new ComparisonNode(Field("Spec"), ComparisonOperator.Contains, Literal("code")),
                context));
        Assert.Equal(
            TruthValue.True,
            _evaluator.Evaluate(
                new ComparisonNode(Field("Text"), ComparisonOperator.Contains, Literal("105-c06")),
                context));
        Assert.Equal(
            TruthValue.Unknown,
            _evaluator.Evaluate(
                new ComparisonNode(Field("FiberList"), ComparisonOperator.StartsWith, Literal("Cotton")),
                context));
    }

    /// <summary>验证比较节点的 CaseSensitive 选项作用于字符串相等、Contains、Regex。</summary>
    [Fact]
    public void CaseSensitiveOption_IsRespected()
    {
        var context = new ConditionContext(new Dictionary<string, object?>
        {
            ["Code"] = "ABC-01"
        });

        Assert.Equal(
            TruthValue.False,
            _evaluator.Evaluate(
                new ComparisonNode(Field("Code"), ComparisonOperator.Equal, Literal("abc-01"))
                {
                    CaseSensitive = true
                },
                context));
        Assert.Equal(
            TruthValue.False,
            _evaluator.Evaluate(
                new ComparisonNode(Field("Code"), ComparisonOperator.Contains, Literal("abc"))
                {
                    CaseSensitive = true
                },
                context));
        Assert.Equal(
            TruthValue.True,
            _evaluator.Evaluate(
                new ComparisonNode(Field("Code"), ComparisonOperator.Contains, Literal("ABC"))
                {
                    CaseSensitive = true
                },
                context));
        Assert.Equal(
            TruthValue.True,
            _evaluator.Evaluate(
                new ComparisonNode(Field("Code"), ComparisonOperator.Equal, Literal("abc-01")),
                context));
        Assert.Equal(
            TruthValue.False,
            _evaluator.Evaluate(
                new ComparisonNode(Field("Code"), ComparisonOperator.Regex, Literal("^abc"))
                {
                    CaseSensitive = true
                },
                context));
    }

    /// <summary>验证 todate 支持可选精确格式，并拒绝与格式不符的日期字符串。</summary>
    [Fact]
    public void ToDate_WithExactFormat_IsDeterministic()
    {
        var context = new ConditionContext(new Dictionary<string, object?>
        {
            ["SlashDate"] = "01/02/2026"
        });

        var exact = new FunctionExpression("todate", new ValueExpression[]
        {
            Field("SlashDate"),
            Literal("dd/MM/yyyy")
        });
        Assert.Equal(
            new DateTime(2026, 2, 1),
            _evaluator.EvaluateValue(exact, context).Value);

        var mismatched = new FunctionExpression("todate", new ValueExpression[]
        {
            Field("SlashDate"),
            Literal("yyyy-MM-dd")
        });
        Assert.Equal(
            EvaluationValueState.Failed,
            _evaluator.EvaluateValue(mismatched, context).State);
    }

    /// <summary>
    /// 验证索引与列表构造：列表下标、字典键、字符串下标、越界返回 Missing，并可组合构造新列表。
    /// </summary>
    [Fact]
    public void IndexAndListExpressions_Work()
    {
        var context = new ConditionContext(new Dictionary<string, object?>
        {
            ["Items"] = new[] { "A", "B", "C" },
            ["Map"] = new Dictionary<string, object?> { ["Key"] = "Value" },
            ["Text"] = "abc"
        });

        Assert.Equal("B", _evaluator.EvaluateValue(
            new IndexExpression(Field("Items"), Literal(1)), context).Value);
        Assert.Equal("Value", _evaluator.EvaluateValue(
            new IndexExpression(Field("Map"), Literal("key")), context).Value);
        Assert.Equal("a", _evaluator.EvaluateValue(
            new IndexExpression(Field("Text"), Literal(0)), context).Value);

        Assert.Equal(
            EvaluationValueState.Missing,
            _evaluator.EvaluateValue(new IndexExpression(Field("Map"), Literal("missing")), context).State);
        Assert.Equal(
            EvaluationValueState.Missing,
            _evaluator.EvaluateValue(new IndexExpression(Field("Items"), Literal(9)), context).State);

        var listValue = _evaluator.EvaluateValue(
            new ListExpression(new ValueExpression[]
            {
                new IndexExpression(Field("Items"), Literal(0)),
                Literal("X"),
                Literal(2)
            }),
            context);

        Assert.True(ValueCoercion.TryEnumerateCollection(listValue.Value, out var listItems));
        Assert.Equal(new object?[] { "A", "X", 2 }, listItems);
    }

    /// <summary>验证 Map 映射与 Filter 过滤对集合逐项绑定变量，并正确传播未解析值。</summary>
    [Fact]
    public void MapAndFilterExpressions_Work()
    {
        var context = new ConditionContext(new Dictionary<string, object?>
        {
            ["Numbers"] = new[] { 1, 2, 3, 4 }
        });

        var mapped = _evaluator.EvaluateValue(
            new MapExpression(
                Field("Numbers"),
                "n",
                new ArithmeticExpression(ArithmeticOperator.Multiply, new VariableExpression("n"), Literal(2))),
            context);

        Assert.True(ValueCoercion.TryEnumerateCollection(mapped.Value, out var mappedItems));
        Assert.Equal(new object?[] { 2m, 4m, 6m, 8m }, mappedItems);

        var filtered = _evaluator.EvaluateValue(
            new FilterExpression(
                Field("Numbers"),
                "n",
                new ComparisonNode(new VariableExpression("n"), ComparisonOperator.GreaterThan, Literal(2))),
            context);

        Assert.True(ValueCoercion.TryEnumerateCollection(filtered.Value, out var filteredItems));
        Assert.Equal(new object?[] { 3, 4 }, filteredItems);

        var unresolved = _evaluator.EvaluateValue(
            new MapExpression(Field("Numbers"), "n", Field("Absent")),
            context);
        Assert.Equal(EvaluationValueState.Missing, unresolved.State);
    }

    /// <summary>验证 Switch 分支匹配、默认分支、无默认失败以及 case 无法求值时返回 Unknown。</summary>
    [Fact]
    public void SwitchExpression_Works()
    {
        var context = new ConditionContext(new Dictionary<string, object?>
        {
            ["Code"] = "B"
        });

        var switchExpression = new SwitchExpression(
            Field("Code"),
            new[]
            {
                new SwitchCase(Literal("A"), Literal("Alpha")),
                new SwitchCase(Literal("b"), Literal("Beta"))
            },
            Literal("Other"));

        Assert.Equal("Beta", _evaluator.EvaluateValue(switchExpression, context).Value);

        var defaultContext = new ConditionContext(new Dictionary<string, object?>
        {
            ["Code"] = "Z"
        });
        Assert.Equal("Other", _evaluator.EvaluateValue(switchExpression, defaultContext).Value);

        var noDefault = new SwitchExpression(
            Field("Code"),
            new[] { new SwitchCase(Literal("A"), Literal("Alpha")) });
        Assert.Equal(
            EvaluationValueState.Failed,
            _evaluator.EvaluateValue(noDefault, context).State);

        var unknownCase = new SwitchExpression(
            Field("Code"),
            new[] { new SwitchCase(Field("Absent"), Literal("Alpha")) },
            Literal("Other"));
        Assert.Equal(
            EvaluationValueState.Unknown,
            _evaluator.EvaluateValue(unknownCase, context).State);
    }

    /// <summary>
    /// 验证集合/字符串函数：distinct/union/intersect/first/last/join/split/substring/regexextract，
    /// 以及 replace 的大小写敏感开关。
    /// </summary>
    [Fact]
    public void CollectionAndStringFunctions_Work()
    {
        var context = new ConditionContext(new Dictionary<string, object?>
        {
            ["Tags"] = new[] { "Cotton", "Wool", "Cotton", "skip" },
            ["More"] = new[] { "Wool", "Silk" },
            ["Empty"] = Array.Empty<string>(),
            ["Text"] = "ISO 105-C06",
            ["Csv"] = "a,b,c",
            ["Mixed"] = "Abc-abc"
        });

        var distinct = _evaluator.EvaluateValue(
            new FunctionExpression("distinct", new ValueExpression[] { Field("Tags") }), context);
        Assert.True(ValueCoercion.TryEnumerateCollection(distinct.Value, out var distinctItems));
        Assert.Equal(new object?[] { "Cotton", "Wool", "skip" }, distinctItems);

        var union = _evaluator.EvaluateValue(
            new FunctionExpression("union", new ValueExpression[] { Field("Tags"), Field("More") }), context);
        Assert.True(ValueCoercion.TryEnumerateCollection(union.Value, out var unionItems));
        Assert.Equal(new object?[] { "Cotton", "Wool", "skip", "Silk" }, unionItems);

        var intersect = _evaluator.EvaluateValue(
            new FunctionExpression("intersect", new ValueExpression[] { Field("Tags"), Field("More") }), context);
        Assert.True(ValueCoercion.TryEnumerateCollection(intersect.Value, out var intersectItems));
        Assert.Equal(new object?[] { "Wool" }, intersectItems);

        Assert.Equal("Wool", _evaluator.EvaluateValue(
            new FunctionExpression("first", new ValueExpression[] { Field("More") }), context).Value);
        Assert.Equal("Silk", _evaluator.EvaluateValue(
            new FunctionExpression("last", new ValueExpression[] { Field("More") }), context).Value);
        Assert.Equal(
            EvaluationValueState.Missing,
            _evaluator.EvaluateValue(
                new FunctionExpression("first", new ValueExpression[] { Field("Empty") }), context).State);

        Assert.Equal("Cotton,Wool,skip", _evaluator.EvaluateValue(
            new FunctionExpression("join", new ValueExpression[]
            {
                new FunctionExpression("distinct", new ValueExpression[] { Field("Tags") }),
                Literal(",")
            }), context).Value);

        var split = _evaluator.EvaluateValue(
            new FunctionExpression("split", new ValueExpression[] { Field("Csv"), Literal(",") }), context);
        Assert.True(ValueCoercion.TryEnumerateCollection(split.Value, out var splitItems));
        Assert.Equal(new object?[] { "a", "b", "c" }, splitItems);

        Assert.Equal("105", _evaluator.EvaluateValue(
            new FunctionExpression("substring", new ValueExpression[]
            {
                Field("Text"),
                Literal(4),
                Literal(3)
            }), context).Value);
        Assert.Equal("105-C06", _evaluator.EvaluateValue(
            new FunctionExpression("substring", new ValueExpression[] { Field("Text"), Literal(4) }),
            context).Value);

        Assert.Equal("C06", _evaluator.EvaluateValue(
            new FunctionExpression("regexextract", new ValueExpression[]
            {
                Field("Text"),
                Literal(@"^ISO\s+(\d+)-([A-Z]\d+)$"),
                Literal(2)
            }), context).Value);
        Assert.Null(_evaluator.EvaluateValue(
            new FunctionExpression("regexextract", new ValueExpression[]
            {
                Field("Text"),
                Literal("NOMATCH")
            }), context).Value);

        Assert.Equal("Abc-abc", _evaluator.EvaluateValue(
            new FunctionExpression("replace", new ValueExpression[]
            {
                Field("Mixed"),
                Literal("ABC"),
                Literal("X"),
                Literal(true)
            }), context).Value);
        Assert.Equal("X-X", _evaluator.EvaluateValue(
            new FunctionExpression("replace", new ValueExpression[]
            {
                Field("Mixed"),
                Literal("ABC"),
                Literal("X"),
                Literal(false)
            }), context).Value);
    }
}
