using OdmNx.Host.Domain.Enums;
using OdmNx.Host.Domain.Primitives;
using OdmNx.Host.Domain.ValueObjects;

namespace OdmNx.Host.Domain.Aggregates.Buyers;

/// <summary>
/// 买家套餐行（owned 实体）：把套餐具体绑定到某个 TestItem / StandardFamily / Standard 作用域，
/// 声明其规则集引用、优先级与默认行标记。
/// </summary>
public sealed class PackageItemLine : Entity<Guid>
{
    private readonly List<CapabilityProviderBinding> _capabilityBindings = new();

    private PackageItemLine()
    {
    }

    internal PackageItemLine(
        BuyerPackageLineId lineId,
        TestItemId? testItemId,
        StandardFamilyId? standardFamilyId,
        StandardId? standardId,
        string? ruleSetRef,
        int? priority,
        bool isDefault,
        string? description,
        IEnumerable<CapabilityProviderBinding>? capabilityBindings = null)
        : base(Guid.NewGuid())
    {
        LineId = lineId;
        SetTargets(testItemId, standardFamilyId, standardId);
        RuleSetRef = NormalizeRuleSetRef(ruleSetRef);
        Priority = BuyerValidation.ValidatePriority(priority);
        IsDefault = isDefault;
        Description = NormalizeDescription(description);
        _capabilityBindings.AddRange(CapabilityProviderBinding.NormalizeBindings(capabilityBindings));
    }

    /// <summary>套餐行业务标识（套餐内唯一，忽略大小写）。</summary>
    public BuyerPackageLineId LineId { get; private set; } = null!;

    /// <summary>目标测试项（可选，三个目标至少一个）。</summary>
    public TestItemId? TestItemId { get; private set; }

    /// <summary>目标标准族（可选）。</summary>
    public StandardFamilyId? StandardFamilyId { get; private set; }

    /// <summary>目标标准（可选）。</summary>
    public StandardId? StandardId { get; private set; }

    /// <summary>该套餐行关联的规则集引用（Phase 6 映射为作用域发布快照）。</summary>
    public string? RuleSetRef { get; private set; }

    /// <summary>同目标多套餐行竞争时的默认优先级（可选，>= 0）。</summary>
    public int? Priority { get; private set; }

    /// <summary>是否默认套餐行。</summary>
    public bool IsDefault { get; private set; }

    /// <summary>描述（可选）。</summary>
    public string? Description { get; private set; }

    /// <summary>该套餐行声明的能力槽位提供者绑定集合，只读视图。</summary>
    public IReadOnlyList<CapabilityProviderBinding> CapabilityBindings => _capabilityBindings.AsReadOnly();

    /// <summary>更新套餐行内容（LineId 不可变）；capabilityBindings 为 null 时保留原有绑定。</summary>
    internal void Update(
        TestItemId? testItemId,
        StandardFamilyId? standardFamilyId,
        StandardId? standardId,
        string? ruleSetRef,
        int? priority,
        bool isDefault,
        string? description,
        IEnumerable<CapabilityProviderBinding>? capabilityBindings = null)
    {
        SetTargets(testItemId, standardFamilyId, standardId);
        RuleSetRef = NormalizeRuleSetRef(ruleSetRef);
        Priority = BuyerValidation.ValidatePriority(priority);
        IsDefault = isDefault;
        Description = NormalizeDescription(description);
        if (capabilityBindings is not null)
        {
            _capabilityBindings.Clear();
            _capabilityBindings.AddRange(CapabilityProviderBinding.NormalizeBindings(capabilityBindings));
        }
    }

    /// <summary>校验目标三选一至少存在一个，并赋值。</summary>
    private void SetTargets(TestItemId? testItemId, StandardFamilyId? standardFamilyId, StandardId? standardId)
    {
        if (testItemId is null && standardFamilyId is null && standardId is null)
            throw new DomainException(
                $"Package line '{LineId?.Value}' must target at least one TestItem, StandardFamily or Standard.",
                "BUYER_PACKAGE_LINE_TARGET_REQUIRED");

        TestItemId = testItemId;
        StandardFamilyId = standardFamilyId;
        StandardId = standardId;
    }

    /// <summary>归一化可选规则集引用。</summary>
    private static string? NormalizeRuleSetRef(string? value)
        => BuyerValidation.NormalizeOptional(
            value,
            BuyerValidation.RuleSetRefMaxLength,
            "Rule set reference",
            "BUYER_PACKAGE_LINE_RULESET_REF_TOO_LONG");

    /// <summary>归一化可选描述。</summary>
    private static string? NormalizeDescription(string? value)
        => BuyerValidation.NormalizeOptional(
            value,
            BuyerValidation.DescriptionMaxLength,
            "Description",
            "BUYER_PACKAGE_LINE_DESCRIPTION_TOO_LONG");
}
