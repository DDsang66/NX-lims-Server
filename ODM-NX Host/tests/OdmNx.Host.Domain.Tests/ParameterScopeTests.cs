using OdmNx.Host.Domain.Aggregates.ParameterScopes;
using OdmNx.Host.Domain.Enums;
using OdmNx.Host.Domain.Primitives;
using OdmNx.Host.Domain.ValueObjects;
using Xunit;

namespace OdmNx.Host.Domain.Tests;

public sealed class ParameterScopeTests
{
    /// <summary>验证标准聚合的创建、能力去重、贡献声明与状态行为。</summary>
    [Fact]
    public void Standard_CreateCapabilitiesAndContributions()
    {
        var familyId = StandardFamilyId.Create("ISO-FAMILY");
        var standard = Standard.Create(
            StandardId.Create("ISO 12945-2"),
            "Pilling Resistance",
            familyId,
            description: "  pilling method  ",
            ruleSetRef: "std-12945-v1",
            providedCapabilities: new[] { "PillingTest", " pillingtest ", "PreWashProcedure" },
            standardCode: "  ISO 12945-2:2020  ");

        Assert.Equal("ISO 12945-2", standard.Id.Value);
        Assert.Equal("ISO 12945-2:2020", standard.Code.Value);
        Assert.Equal("Pilling Resistance", standard.Name);
        Assert.Equal("pilling method", standard.Description);
        Assert.Equal(familyId, standard.FamilyId);
        Assert.Equal(ScopeStatus.Draft, standard.Status);
        Assert.Equal(new[] { "PillingTest", "PreWashProcedure" }, standard.ProvidedCapabilities);

        var contribution = standard.SetContribution(
            "PillingGrade",
            isDefaultProducer: true,
            priority: 10,
            requiredInputs: new[] { "  FabricStructure ", "FabricStructure", "WashCycles" });
        Assert.True(contribution.IsDefaultProducer);
        Assert.Equal(10, contribution.Priority);
        Assert.Equal(new[] { "FabricStructure", "WashCycles" }, contribution.RequiredInputs);

        standard.SetContribution("PillingGrade", isDefaultProducer: false, priority: 20, requiredInputs: null);
        var same = Assert.Single(standard.ProvidedParameters);
        Assert.False(same.IsDefaultProducer);
        Assert.Equal(20, same.Priority);
        Assert.Empty(same.RequiredInputs);

        Assert.True(standard.AddCapability("PreWashProcedure") == false);
        Assert.False(standard.RemoveCapability("NotExist"));
        Assert.True(standard.RemoveCapability("PillingTest"));
        Assert.True(standard.RemoveContribution("pillinggrade"));
        Assert.Empty(standard.ProvidedParameters);

        standard.UpdateBasicInfo("Pilling v2", null, null, null, new[] { "X" });
        Assert.Equal("Pilling v2", standard.Name);
        Assert.Equal("ISO 12945-2:2020", standard.Code.Value);
        Assert.Null(standard.FamilyId);
        Assert.Equal(new[] { "X" }, standard.ProvidedCapabilities);

        standard.ChangeStatus(ScopeStatus.Active);
        Assert.Equal(ScopeStatus.Active, standard.Status);

        Assert.Throws<DomainException>(() => standard.SetContribution("BadPriority", priority: -1));
        Assert.Throws<DomainException>(() => Standard.Create(StandardId.Create("S"), " "));
        Assert.Throws<DomainException>(() => Standard.Create(
            StandardId.Create("S"), "N", standardCode: new string('A', StandardCode.MaxLength + 1)));
        Assert.Throws<DomainException>(() => Standard.Create(
            StandardId.Create("S"), "N", providedCapabilities: new[] { " " }));
    }

    /// <summary>验证标准族与设备/程序配置的基本行为，以及不同作用域 Id 类型不可混用。</summary>
    [Fact]
    public void StandardFamilyAndProcedureProfile_WorkWithDistinctIds()
    {
        var family = StandardFamily.Create(
            StandardFamilyId.Create("ISO-13936"),
            "Seam Slippage Family",
            providedCapabilities: new[] { "PreWashProcedure" });
        Assert.Equal("ISO-13936", family.Code);
        Assert.Equal("Seam Slippage Family", family.Name);
        Assert.Equal(new[] { "PreWashProcedure" }, family.ProvidedCapabilities);
        family.SetContribution("WashTemperature", priority: 0);
        Assert.Single(family.ProvidedParameters);
        family.UpdateBasicInfo("New Family", "desc", "ref-v2", new[] { "CapA" });
        Assert.Equal("New Family", family.Name);
        Assert.Equal("ref-v2", family.RuleSetRef);
        Assert.Equal(new[] { "CapA" }, family.ProvidedCapabilities);

        var profile = ProcedureProfile.Create(
            ProcedureProfileId.Create("Miele-W1"),
            "Miele Program W1",
            providedCapabilities: new[] { "PreWashProcedure" });
        Assert.Equal("Miele Program W1", profile.Name);
        profile.SetContribution("WashProgram", requiredInputs: new[] { "MachineModel" });
        Assert.Single(profile.ProvidedParameters);
        Assert.Equal(new[] { "MachineModel" }, Assert.Single(profile.ProvidedParameters).RequiredInputs);

        var standardId = StandardId.Create("X");
        var familyId = StandardFamilyId.Create("X");
        Assert.False(standardId.Equals(familyId));
        Assert.False(familyId.Equals(standardId));
    }
}
