using OdmNx.Host.Domain.Aggregates.TestItems;
using OdmNx.Host.Domain.Enums;
using OdmNx.Host.Domain.Primitives;
using OdmNx.Host.Domain.ValueObjects;
using Xunit;

namespace OdmNx.Host.Domain.Tests;

public sealed class TestItemTests
{
    /// <summary>验证测试项创建默认值、基本校验与标识忽略大小写。</summary>
    [Fact]
    public void Create_SetsDefaultsAndValidates()
    {
        var item = TestItem.Create(
            TestItemId.Create("DIM_001"),
            "Dimensional Stability",
            "尺寸稳定性",
            description: "  test desc  ",
            TestGroup.Physics);

        Assert.Equal("DIM_001", item.Id.Value);
        Assert.Equal("Dimensional Stability", item.NameEn);
        Assert.Equal("test desc", item.Description);
        Assert.Equal(TestGroup.Physics, item.Group);
        Assert.True(item.IsFeasible);
        Assert.Equal(TestItemStatus.Draft, item.Status);
        Assert.Empty(item.RequirementGroups);

        Assert.Equal(TestItemId.Create("dim_001"), TestItemId.Create("DIM_001"));

        Assert.Throws<DomainException>(() => TestItemId.Create(" "));
        Assert.Throws<DomainException>(() => TestItem.Create(
            TestItemId.Create("X"),
            " ",
            "中文",
            null,
            TestGroup.Physics));
        Assert.Throws<DomainException>(() => TestItem.Create(
            TestItemId.Create("X"),
            "EN",
            "中文",
            null,
            (TestGroup)999));
    }

    /// <summary>验证基本信息更新与状态变更。</summary>
    [Fact]
    public void UpdateAndChangeStatus_Work()
    {
        var item = CreateItem();
        item.UpdateBasicInfo("New En", "新中文", null, TestGroup.Wet, false);
        Assert.Equal("New En", item.NameEn);
        Assert.Equal("新中文", item.NameChn);
        Assert.Null(item.Description);
        Assert.Equal(TestGroup.Wet, item.Group);
        Assert.False(item.IsFeasible);

        item.ChangeStatus(TestItemStatus.Active);
        Assert.Equal(TestItemStatus.Active, item.Status);
        Assert.Throws<DomainException>(() => item.ChangeStatus((TestItemStatus)999));
    }

    /// <summary>验证需求组的添加、重复保护、更新、查找与移除。</summary>
    [Fact]
    public void RequirementGroups_WorkAndEnforceUniqueKeys()
    {
        var item = CreateItem();
        var group = item.AddRequirementGroup("Base", "基础需求", RequirementGroupRole.Result, "{\"$type\":\"and\"}");
        Assert.Equal("Base", group.GroupKey);
        Assert.Equal("基础需求", group.DisplayName);
        Assert.Equal(RequirementGroupRole.Result, group.Role);
        Assert.Equal("{\"$type\":\"and\"}", group.ActivationConditionJson);

        Assert.Throws<DomainException>(() => item.AddRequirementGroup("base"));
        Assert.Same(group, item.FindRequirementGroup("BASE"));
        Assert.Same(group, item.GetRequirementGroup("base"));

        item.UpdateRequirementGroup("Base", null, RequirementGroupRole.Preparation, null);
        Assert.Null(group.DisplayName);
        Assert.Equal(RequirementGroupRole.Preparation, group.Role);
        Assert.Null(group.ActivationConditionJson);

        Assert.True(item.RemoveRequirementGroup("base"));
        Assert.False(item.RemoveRequirementGroup("base"));
        Assert.Throws<DomainException>(() => item.GetRequirementGroup("base"));
    }

    /// <summary>验证需求项的添加/更新/移除、重复保护与缺失策略/默认值一致性。</summary>
    [Fact]
    public void Requirements_WorkAndValidateDefaults()
    {
        var item = CreateItem();
        item.AddRequirementGroup("Base");

        var requirement = item.AddRequirement(
            "Base",
            "FiberType",
            isRequired: true,
            missingPolicy: RequirementMissingPolicy.RequireInput,
            sourcePreference: "  ISO ");
        Assert.Equal("FiberType", requirement.ParamName);
        Assert.True(requirement.IsRequired);
        Assert.Equal("ISO", requirement.SourcePreference);

        Assert.Throws<DomainException>(() => item.AddRequirement("Base", "fibertype"));

        Assert.Throws<DomainException>(() => item.SetRequirement(
            "Base",
            "WashCycles",
            isRequired: false,
            missingPolicy: RequirementMissingPolicy.UseDefault,
            defaultValue: null));
        Assert.Throws<DomainException>(() => item.SetRequirement(
            "Base",
            "WashCycles",
            isRequired: false,
            missingPolicy: RequirementMissingPolicy.RequireInput,
            defaultValue: 3));

        var updated = item.SetRequirement(
            "Base",
            "FiberType",
            isRequired: false,
            missingPolicy: RequirementMissingPolicy.UseDefault,
            defaultValue: "Cotton");
        Assert.False(updated.IsRequired);
        Assert.Equal("Cotton", updated.DefaultValue);
        Assert.Equal(RequirementMissingPolicy.UseDefault, updated.MissingPolicy);

        Assert.True(item.RemoveRequirement("Base", "FiberType"));
        Assert.False(item.RemoveRequirement("Base", "FiberType"));
    }

    private static TestItem CreateItem() => TestItem.Create(
        TestItemId.Create("DIM_001"),
        "Test Item",
        "测试项",
        null,
        TestGroup.Physics);
}
