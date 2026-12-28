using OdmNx.Host.Domain.Aggregates.Bindings;
using OdmNx.Host.Domain.Aggregates.Buyers;
using OdmNx.Host.Domain.Aggregates.TestItems;
using OdmNx.Host.Domain.Enums;
using OdmNx.Host.Domain.Primitives;
using OdmNx.Host.Domain.ValueObjects;
using Xunit;

namespace OdmNx.Host.Domain.Tests;

public sealed class CapabilityProviderDomainTests
{
    [Fact]
    public void RequirementGroup_RequiredCapabilitiesNormalizeAndUpdate()
    {
        var item = TestItem.Create(
            TestItemId.Create("T1"),
            "Pilling",
            "抗起球",
            null,
            TestGroup.Physics);

        var group = item.AddRequirementGroup(
            "Washed",
            requiredCapabilities: new[] { " PreWashProcedure ", "prewashprocedure", "Other" });

        Assert.Equal(new[] { "PreWashProcedure", "Other" }, group.RequiredCapabilities);

        item.UpdateRequirementGroup("Washed", null, group.Role, null);
        Assert.Equal(new[] { "PreWashProcedure", "Other" }, group.RequiredCapabilities);

        item.UpdateRequirementGroup("Washed", null, group.Role, null, Array.Empty<string>());
        Assert.Empty(group.RequiredCapabilities);
    }

    [Fact]
    public void PackageLine_CapabilityBindingsNormalizeAndRejectDuplicates()
    {
        var buyer = Buyer.Create(BuyerId.Create("B1"), "Buyer", status: ScopeStatus.Active);
        buyer.AddPackage(BuyerPackageId.Create("PKG"), status: ScopeStatus.Active);

        var line = buyer.AddPackageLine(
            BuyerPackageId.Create("PKG"),
            BuyerPackageLineId.Create("L1"),
            testItemId: TestItemId.Create("T1"),
            capabilityBindings: new[]
            {
                new CapabilityProviderBinding(" PreWashProcedure ", " Standard:ISO-6330 ")
            });

        var binding = Assert.Single(line.CapabilityBindings);
        Assert.Equal("PreWashProcedure", binding.Capability);
        Assert.Equal("Standard:ISO-6330", binding.ProviderReference);

        var ex = Assert.Throws<DomainException>(() => buyer.AddPackageLine(
            BuyerPackageId.Create("PKG"),
            BuyerPackageLineId.Create("L2"),
            testItemId: TestItemId.Create("T1"),
            capabilityBindings: new[]
            {
                new CapabilityProviderBinding("PreWashProcedure", "Standard:ISO-6330"),
                new CapabilityProviderBinding("prewashprocedure", "Standard:AATCC-135")
            }));
        Assert.Equal("CAPABILITY_BINDING_DUPLICATE", ex.Code);
    }

    [Fact]
    public void TestItemStandardBinding_CapabilityBindingsAreStoredAndValidated()
    {
        var binding = TestItemStandardBinding.Create(
            TestItemId.Create("T1"),
            StandardId.Create("ISO-12945-2"),
            null,
            capabilityBindings: new[]
            {
                new CapabilityProviderBinding("PreWashProcedure", "Standard:ISO-6330")
            });

        Assert.Equal(
            "Standard:ISO-6330",
            Assert.Single(binding.CapabilityBindings).ProviderReference);

        Assert.Throws<DomainException>(() => TestItemStandardBinding.Create(
            TestItemId.Create("T1"),
            StandardId.Create("ISO-12945-2"),
            null,
            capabilityBindings: new[]
            {
                new CapabilityProviderBinding("PreWashProcedure", "Standard:ISO-6330"),
                new CapabilityProviderBinding("PreWashProcedure", "Standard:AATCC-135")
            }));
    }
}
