using OdmNx.Host.Domain.Aggregates.ParamDefinitions;
using OdmNx.Host.Domain.Enums;
using OdmNx.Host.Domain.Primitives;
using OdmNx.Host.Domain.ValueObjects;
using Xunit;

namespace OdmNx.Host.Domain.Tests;

public sealed class ParamDefinitionTests
{
    /// <summary>验证参数定义创建时的默认值、归一化与字段保存。</summary>
    [Fact]
    public void Create_SetsDefaultsAndCopiesAllowedValues()
    {
        var sourceValues = new List<object?> { "Cotton", 2, true };
        var definition = ParamDefinition.Create(
            ParamDefinitionId.Create("  FiberType  "),
            ParamValueType.String,
            allowedValues: sourceValues);

        sourceValues.Add("Wool");

        Assert.Equal("FiberType", definition.ParamName);
        Assert.Equal("FiberType", definition.DisplayName);
        Assert.Equal(ParamDefinitionStatus.Draft, definition.Status);
        Assert.False(definition.IsActive);
        Assert.Equal(new object?[] { "Cotton", 2, true }, definition.AllowedValues);
    }

    /// <summary>验证参数名、精度与允许值的领域校验。</summary>
    [Fact]
    public void Create_ValidatesInvariants()
    {
        Assert.Throws<DomainException>(() => ParamDefinitionId.Create(" "));
        Assert.Throws<DomainException>(() => ParamDefinitionId.Create(new string('a', ParamDefinitionId.MaxLength + 1)));
        Assert.Throws<DomainException>(() => ParamDefinition.Create(
            ParamDefinitionId.Create("P"),
            ParamValueType.Number,
            precision: 29));
        Assert.Throws<DomainException>(() => ParamDefinition.Create(
            ParamDefinitionId.Create("P"),
            (ParamValueType)999));
        Assert.Throws<DomainException>(() => ParamDefinition.Create(
            ParamDefinitionId.Create("P"),
            ParamValueType.String,
            allowedValues: new object?[] { "ok", null }));
    }

    /// <summary>验证参数名标识比较忽略大小写。</summary>
    [Fact]
    public void ParamDefinitionId_IsCaseInsensitive()
    {
        var left = ParamDefinitionId.Create("FiberType");
        var right = ParamDefinitionId.Create("fibertype");

        Assert.Equal(left, right);
        Assert.Equal(left.GetHashCode(), right.GetHashCode());
    }

    /// <summary>验证更新、启用、废弃的状态转换与废弃后保护。</summary>
    [Fact]
    public void LifecycleAndUpdate_RespectDeprecatedState()
    {
        var definition = ParamDefinition.Create(
            ParamDefinitionId.Create("WashTemperature"),
            ParamValueType.Number,
            displayName: "Wash Temp",
            description: "old",
            unit: "C",
            precision: 1);

        definition.UpdateDetails(
            ParamValueType.Number,
            "Wash Temperature",
            "new",
            "℃",
            2,
            new object?[] { 30, 40 });

        Assert.Equal("Wash Temperature", definition.DisplayName);
        Assert.Equal("℃", definition.Unit);
        Assert.Equal(2, definition.Precision);
        Assert.Equal(new object?[] { 30, 40 }, definition.AllowedValues);

        definition.Activate();
        Assert.True(definition.IsActive);
        definition.Activate(); // 幂等

        definition.Deprecate();
        Assert.Equal(ParamDefinitionStatus.Deprecated, definition.Status);
        definition.Deprecate(); // 幂等

        Assert.Throws<DomainException>(() => definition.Activate());
        Assert.Throws<DomainException>(() => definition.UpdateDetails(
            ParamValueType.String,
            "X",
            null,
            null,
            null,
            null));
    }
}
