using System.Security.Cryptography;
using System.Text;
using OdmNx.Host.Domain.Aggregates.Bindings;
using OdmNx.Host.Domain.Aggregates.Policies;
using OdmNx.Host.Domain.Aggregates.Publications;
using OdmNx.Host.Domain.Enums;
using OdmNx.Host.Domain.Primitives;
using OdmNx.Host.Domain.ValueObjects;
using Xunit;

namespace OdmNx.Host.Domain.Tests;

public sealed class PublicationAndPolicyTests
{
    private const string SampleRuleSetJson =
        "{\"version\":\"1.0.0\",\"schemaVersion\":\"1.0\",\"rules\":[]}";

    /// <summary>验证规则集发布快照引用、内容哈希、草稿更新与生命周期约束。</summary>
    [Fact]
    public void RuleSetPublication_LifecycleAndImmutability_Work()
    {
        var publication = RuleSetPublication.Create(
            RuleSetScopeType.Global,
            "ignored",
            " 1.0.0 ",
            null,
            $" {SampleRuleSetJson} ");

        Assert.Equal(RuleSetScopeType.Global, publication.ScopeType);
        Assert.Equal(string.Empty, publication.ScopeKey);
        Assert.Equal("1.0.0", publication.Version);
        Assert.Equal("1.0", publication.SchemaVersion);
        Assert.Equal("Global@1.0.0", publication.Reference);
        Assert.Equal(SampleRuleSetJson, publication.RuleSetJson);
        Assert.Equal(RuleSetPublicationStatus.Draft, publication.Status);
        Assert.Equal(ComputeHash(SampleRuleSetJson), publication.ContentHash);

        var scoped = RuleSetPublication.Create(
            RuleSetScopeType.TestItem,
            " DIM_001 ",
            "2.0",
            "1.0",
            SampleRuleSetJson);
        Assert.Equal("TestItem:DIM_001@2.0", scoped.Reference);
        Assert.Equal("DIM_001", scoped.ScopeKey);
        Assert.Throws<DomainException>(() => RuleSetPublication.Create(
            RuleSetScopeType.TestItem,
            " ",
            "1.0",
            "1.0",
            SampleRuleSetJson));
        Assert.Throws<DomainException>(() => RuleSetPublication.Create(
            RuleSetScopeType.Global,
            null,
            "1.0",
            "1.0",
            " "));
        Assert.Throws<DomainException>(() => RuleSetPublication.Create(
            (RuleSetScopeType)999,
            null,
            "1.0",
            "1.0",
            SampleRuleSetJson));

        Assert.Throws<DomainException>(() => publication.Activate(DateTime.UtcNow, "a"));

        var updatedJson = "{\"version\":\"1.0.0\",\"schemaVersion\":\"1.0\",\"rules\":[ ]}";
        publication.UpdateDraftContent(updatedJson);
        Assert.Equal(updatedJson, publication.RuleSetJson);
        Assert.NotEqual(ComputeHash(SampleRuleSetJson), publication.ContentHash);
        Assert.Equal(ComputeHash(updatedJson), publication.ContentHash);

        var publishedAt = new DateTime(2026, 12, 24, 8, 0, 0, DateTimeKind.Utc);
        publication.Publish(publishedAt, " alice ");
        Assert.Equal(RuleSetPublicationStatus.Published, publication.Status);
        Assert.Equal(publishedAt, publication.PublishedAtUtc);
        Assert.Equal("alice", publication.PublishedBy);
        Assert.Throws<DomainException>(() => publication.UpdateDraftContent(SampleRuleSetJson));
        Assert.Throws<DomainException>(() => publication.Publish(publishedAt, "alice"));

        var activatedAt = new DateTime(2026, 12, 24, 9, 0, 0, DateTimeKind.Utc);
        publication.Activate(activatedAt, "bob");
        Assert.Equal(RuleSetPublicationStatus.Active, publication.Status);
        Assert.Equal(activatedAt, publication.ActivatedAtUtc);
        Assert.Equal("bob", publication.ActivatedBy);

        publication.Activate(activatedAt.AddHours(1), "bob");
        Assert.Equal(activatedAt, publication.ActivatedAtUtc);

        publication.Archive();
        Assert.Equal(RuleSetPublicationStatus.Archived, publication.Status);
        publication.Archive();
        Assert.Equal(RuleSetPublicationStatus.Archived, publication.Status);

        Assert.Throws<DomainException>(() => RuleSetPublication.Create(
            RuleSetScopeType.Global,
            null,
            "1.0",
            "1.0",
            SampleRuleSetJson).Publish(publishedAt, new string('a', RuleSetPublication.ActorMaxLength + 1)));
    }

    /// <summary>验证测试项-标准绑定的目标二选一、额外需求与更新规则。</summary>
    [Fact]
    public void TestItemStandardBinding_TargetsAndRequirements_Work()
    {
        var effective = new DateTime(2026, 12, 25, 0, 0, 0, DateTimeKind.Local);
        var binding = TestItemStandardBinding.Create(
            TestItemId.Create("DIM_001"),
            StandardId.Create("ISO-12945-2"),
            null,
            " supplement-ref ",
            " producer ",
            10,
            ScopeStatus.Active,
            effective);

        Assert.Equal("DIM_001", binding.TestItemId.Value);
        Assert.Equal("ISO-12945-2", binding.StandardId!.Value);
        Assert.Null(binding.StandardFamilyId);
        Assert.Equal("supplement-ref", binding.SupplementRuleSetRef);
        Assert.Equal("producer", binding.ProducerPreference);
        Assert.Equal(10, binding.Priority);
        Assert.Equal(ScopeStatus.Active, binding.Status);
        Assert.Equal(DateTimeKind.Utc, binding.EffectiveDateUtc!.Value.Kind);
        Assert.Empty(binding.ExtraParameterRequirements);

        Assert.Throws<DomainException>(() => TestItemStandardBinding.Create(
            TestItemId.Create("DIM_001"),
            null,
            null));
        Assert.Throws<DomainException>(() => TestItemStandardBinding.Create(
            TestItemId.Create("DIM_001"),
            StandardId.Create("ISO-12945-2"),
            StandardFamilyId.Create("ISO-12945")));
        Assert.Throws<DomainException>(() => TestItemStandardBinding.Create(
            TestItemId.Create("DIM_001"),
            StandardId.Create("ISO-12945-2"),
            null,
            priority: -1));
        Assert.Throws<DomainException>(() => TestItemStandardBinding.Create(
            TestItemId.Create("DIM_001"),
            StandardId.Create("ISO-12945-2"),
            null,
            status: (ScopeStatus)999));

        var requirement = binding.SetRequirement(
            "WashCycles",
            isRequired: false,
            RequirementMissingPolicy.UseDefault,
            defaultValue: 3,
            sourcePreference: " ISO ");
        Assert.Equal("WashCycles", requirement.ParamName);
        Assert.Equal(3, requirement.DefaultValue);
        Assert.Equal("ISO", requirement.SourcePreference);

        var updated = binding.SetRequirement(
            " washcycles ",
            isRequired: true,
            RequirementMissingPolicy.RequireInput);
        Assert.Same(requirement, updated);
        Assert.Single(binding.ExtraParameterRequirements);
        Assert.True(updated.IsRequired);
        Assert.Null(updated.DefaultValue);
        Assert.Throws<DomainException>(() => binding.SetRequirement(
            "Other",
            false,
            RequirementMissingPolicy.UseDefault));
        Assert.Throws<DomainException>(() => binding.SetRequirement(
            "Other",
            false,
            RequirementMissingPolicy.RequireInput,
            defaultValue: 1));

        binding.Update(
            null,
            StandardFamilyId.Create("ISO-12945"),
            null,
            null,
            null,
            ScopeStatus.Draft,
            null);
        Assert.Null(binding.StandardId);
        Assert.Equal("ISO-12945", binding.StandardFamilyId!.Value);
        Assert.Equal(ScopeStatus.Draft, binding.Status);
        Assert.Throws<DomainException>(() => binding.Update(null, null, null, null, null, ScopeStatus.Draft, null));

        binding.ChangeStatus(ScopeStatus.Active);
        Assert.Equal(ScopeStatus.Active, binding.Status);
        Assert.True(binding.RemoveRequirement("WASHCYCLES"));
        Assert.False(binding.RemoveRequirement("WASHCYCLES"));
    }

    /// <summary>验证需求策略与适用性策略的字段归一化、校验和状态流转。</summary>
    [Fact]
    public void Policies_CreateUpdateAndValidate()
    {
        var publicationId = Guid.NewGuid();
        var requirementPolicy = RequirementPolicy.Create(
            " PreWash ",
            RuleSetScopeType.TestItem,
            " DIM_001 ",
            publicationId,
            isEnabled: true);
        Assert.Equal("PreWash", requirementPolicy.PolicyKey);
        Assert.Equal("DIM_001", requirementPolicy.ScopeKey);
        Assert.Equal(publicationId, requirementPolicy.RuleSetPublicationId);
        Assert.True(requirementPolicy.IsEnabled);
        Assert.Equal(ScopeStatus.Draft, requirementPolicy.Status);

        var globalPolicy = RequirementPolicy.Create(
            "Global",
            RuleSetScopeType.Global,
            "ignored",
            publicationId);
        Assert.Equal(string.Empty, globalPolicy.ScopeKey);
        Assert.Throws<DomainException>(() => RequirementPolicy.Create(
            " ",
            RuleSetScopeType.Global,
            null,
            publicationId));
        Assert.Throws<DomainException>(() => RequirementPolicy.Create(
            "Key",
            RuleSetScopeType.Global,
            null,
            Guid.Empty));
        Assert.Throws<DomainException>(() => RequirementPolicy.Create(
            "Key",
            RuleSetScopeType.TestItem,
            " ",
            publicationId));
        Assert.Throws<DomainException>(() => RequirementPolicy.Create(
            "Key",
            RuleSetScopeType.StandardFamily,
            "ISO-12945",
            publicationId));
        Assert.Throws<DomainException>(() => RequirementPolicy.Create(
            "Key",
            RuleSetScopeType.Standard,
            "ISO-12945-1",
            publicationId));

        requirementPolicy.Update(Guid.NewGuid(), false);
        Assert.False(requirementPolicy.IsEnabled);
        requirementPolicy.ChangeStatus(ScopeStatus.Active);
        Assert.Equal(ScopeStatus.Active, requirementPolicy.Status);
        Assert.Throws<DomainException>(() => requirementPolicy.ChangeStatus((ScopeStatus)999));

        var condition = "{\"$type\":\"comparison\"}";
        var applicabilityPolicy = ApplicabilityPolicy.Create(
            " ExcludeDim ",
            RuleSetScopeType.Standard,
            " ISO-12945-2 ",
            ApplicabilityTargetType.RequirementGroup,
            " Base ",
            condition,
            ApplicabilityOutcome.NotApplicable,
            " STANDARD_SCOPE_EXCLUDED ",
            " excluded ",
            "2.0");
        Assert.Equal("ExcludeDim", applicabilityPolicy.PolicyKey);
        Assert.Equal("ISO-12945-2", applicabilityPolicy.ScopeKey);
        Assert.Equal("Base", applicabilityPolicy.TargetKey);
        Assert.Equal(condition, applicabilityPolicy.ConditionJson);
        Assert.Equal(ApplicabilityOutcome.NotApplicable, applicabilityPolicy.Outcome);
        Assert.Equal("STANDARD_SCOPE_EXCLUDED", applicabilityPolicy.ReasonCode);
        Assert.Equal("excluded", applicabilityPolicy.ReasonText);
        Assert.Equal("2.0", applicabilityPolicy.Version);
        Assert.Equal(ScopeStatus.Draft, applicabilityPolicy.Status);

        Assert.Throws<DomainException>(() => ApplicabilityPolicy.Create(
            "Key",
            RuleSetScopeType.Global,
            null,
            ApplicabilityTargetType.TestItem,
            null,
            " ",
            ApplicabilityOutcome.Applicable,
            "OK"));
        Assert.Throws<DomainException>(() => ApplicabilityPolicy.Create(
            "Key",
            RuleSetScopeType.Global,
            null,
            ApplicabilityTargetType.TestItem,
            null,
            condition,
            ApplicabilityOutcome.Applicable,
            " "));
        Assert.Throws<DomainException>(() => ApplicabilityPolicy.Create(
            "Key",
            RuleSetScopeType.Global,
            null,
            ApplicabilityTargetType.TestItem,
            null,
            condition,
            (ApplicabilityOutcome)999,
            "OK"));
        Assert.Throws<DomainException>(() => ApplicabilityPolicy.Create(
            "Key",
            RuleSetScopeType.TestItem,
            " ",
            ApplicabilityTargetType.TestItem,
            null,
            condition,
            ApplicabilityOutcome.Applicable,
            "OK"));
        Assert.Throws<DomainException>(() => ApplicabilityPolicy.Create(
            "Key",
            RuleSetScopeType.ProcedureProfile,
            "Miele",
            ApplicabilityTargetType.Parameter,
            "PillingCycle",
            condition,
            ApplicabilityOutcome.NotApplicable,
            "OK"));

        applicabilityPolicy.Update(
            ApplicabilityTargetType.Parameter,
            " WashCycles ",
            "{\"$type\":\"literal\",\"value\":true}",
            ApplicabilityOutcome.Applicable,
            " PARAM_EXCLUDED ",
            null);
        Assert.Equal(ApplicabilityTargetType.Parameter, applicabilityPolicy.TargetType);
        Assert.Equal("WashCycles", applicabilityPolicy.TargetKey);
        Assert.Equal("PARAM_EXCLUDED", applicabilityPolicy.ReasonCode);
        applicabilityPolicy.ChangeStatus(ScopeStatus.Active);
        Assert.Equal(ScopeStatus.Active, applicabilityPolicy.Status);
    }

    private static string ComputeHash(string content)
        => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(content))).ToLowerInvariant();
}
