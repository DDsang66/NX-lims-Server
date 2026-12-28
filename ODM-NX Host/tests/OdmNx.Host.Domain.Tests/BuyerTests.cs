using OdmNx.Host.Domain.Aggregates.Buyers;
using OdmNx.Host.Domain.Enums;
using OdmNx.Host.Domain.Primitives;
using OdmNx.Host.Domain.ValueObjects;
using Xunit;

namespace OdmNx.Host.Domain.Tests;

public sealed class BuyerTests
{
    /// <summary>验证买家创建、套餐、套餐行与策略的基本行为及校验。</summary>
    [Fact]
    public void Buyer_PackagesLinesAndPolicies_Work()
    {
        var buyer = Buyer.Create(BuyerId.Create("Mango"), "Mango Buyer", "desc");
        Assert.Equal("Mango", buyer.Code);
        Assert.Equal("Mango Buyer", buyer.Name);
        Assert.Equal(ScopeStatus.Draft, buyer.Status);
        Assert.Equal(PackageSelectionPolicyMode.ConflictError, buyer.DefaultPackageSelectionPolicy);

        var package = buyer.AddPackage(
            BuyerPackageId.Create("PKG-A"),
            menuName: " A套餐 ",
            packageCode: "A",
            version: "2.0");
        Assert.Equal("PKG-A", package.PackageId.Value);
        Assert.Equal("A套餐", package.MenuName);
        Assert.Equal("A", package.PackageCode);
        Assert.Equal("2.0", package.Version);
        Assert.Equal(ScopeStatus.Draft, package.Status);
        Assert.Throws<DomainException>(() => buyer.AddPackage(BuyerPackageId.Create("pkg-a")));

        Assert.Throws<DomainException>(() => buyer.AddPackageLine(
            BuyerPackageId.Create("PKG-A"),
            BuyerPackageLineId.Create("L-0")));

        var line = buyer.AddPackageLine(
            BuyerPackageId.Create("PKG-A"),
            BuyerPackageLineId.Create("L-1"),
            testItemId: TestItemId.Create("DIM_001"),
            ruleSetRef: "manual-A-1",
            priority: 10,
            isDefault: true,
            description: "desc");
        Assert.Equal("L-1", line.LineId.Value);
        Assert.Equal("DIM_001", line.TestItemId!.Value);
        Assert.True(line.IsDefault);
        Assert.Equal(10, line.Priority);
        Assert.Throws<DomainException>(() => buyer.AddPackageLine(
            BuyerPackageId.Create("PKG-A"),
            BuyerPackageLineId.Create("l-1"),
            testItemId: TestItemId.Create("DIM_001")));

        var updatedLine = buyer.UpdatePackageLine(
            BuyerPackageId.Create("PKG-A"),
            BuyerPackageLineId.Create("L-1"),
            standardId: StandardId.Create("ISO 12945-2"),
            priority: 5);
        Assert.Null(updatedLine.TestItemId);
        Assert.Equal("ISO 12945-2", updatedLine.StandardId!.Value);
        Assert.Equal(5, updatedLine.Priority);

        buyer.UpdatePackage(
            BuyerPackageId.Create("PKG-A"),
            menuName: "A2",
            packageCode: "A2",
            version: null,
            status: ScopeStatus.Active);
        Assert.Equal("A2", package.MenuName);
        Assert.Equal("1.0", package.Version);
        Assert.Equal(ScopeStatus.Active, package.Status);

        var policy = buyer.AddManualPolicy(
            "PreWashPolicy",
            BuyerManualPolicyType.RequirementPolicy,
            "mango-policy-v1",
            targetScope: "DIM_001",
            targetParameters: new[] { "WashCycles", " washcycles ", "WashTemperature" });
        Assert.Equal("PreWashPolicy", policy.PolicyKey);
        Assert.Equal(new[] { "WashCycles", "WashTemperature" }, policy.TargetParameters);
        Assert.True(policy.IsEnabled);
        Assert.Throws<DomainException>(() => buyer.AddManualPolicy(
            "prewashpolicy",
            BuyerManualPolicyType.OverrideRuleSet,
            "ref"));

        buyer.UpdateManualPolicy(
            "PreWashPolicy",
            BuyerManualPolicyType.OverrideRuleSet,
            "mango-override-v2",
            null,
            new[] { "WashCycles" },
            false);
        Assert.Equal(BuyerManualPolicyType.OverrideRuleSet, policy.PolicyType);
        Assert.Equal("mango-override-v2", policy.RuleSetRef);
        Assert.False(policy.IsEnabled);

        buyer.UpdateBasicInfo("Mango 2", null, PackageSelectionPolicyMode.Priority);
        Assert.Equal("Mango 2", buyer.Name);
        Assert.Equal(PackageSelectionPolicyMode.Priority, buyer.DefaultPackageSelectionPolicy);
        buyer.ChangeStatus(ScopeStatus.Active);
        Assert.Equal(ScopeStatus.Active, buyer.Status);

        Assert.True(buyer.RemovePackageLine(BuyerPackageId.Create("PKG-A"), BuyerPackageLineId.Create("L-1")));
        Assert.False(buyer.RemovePackageLine(BuyerPackageId.Create("PKG-A"), BuyerPackageLineId.Create("L-1")));
        Assert.True(buyer.RemoveManualPolicy("prewashpolicy"));
        Assert.False(buyer.RemoveManualPolicy("PreWashPolicy"));
        Assert.True(buyer.RemovePackage(BuyerPackageId.Create("PKG-A")));
        Assert.False(buyer.RemovePackage(BuyerPackageId.Create("PKG-A")));
    }

    /// <summary>验证非法枚举、负数优先级与空字段的领域校验。</summary>
    [Fact]
    public void Buyer_ValidatesInputs()
    {
        Assert.Throws<DomainException>(() => Buyer.Create(BuyerId.Create("B"), " "));
        Assert.Throws<DomainException>(() => Buyer.Create(
            BuyerId.Create("B"), "Name", status: (ScopeStatus)999));
        Assert.Throws<DomainException>(() => BuyerId.Create(" "));

        var buyer = Buyer.Create(BuyerId.Create("B"), "Name");
        buyer.AddPackage(BuyerPackageId.Create("P"));
        Assert.Throws<DomainException>(() => buyer.AddPackageLine(
            BuyerPackageId.Create("P"),
            BuyerPackageLineId.Create("L"),
            testItemId: TestItemId.Create("T"),
            priority: -1));
        Assert.Throws<DomainException>(() => buyer.AddManualPolicy(
            "P1", BuyerManualPolicyType.RequirementPolicy, " "));
    }
}
