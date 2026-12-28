using OdmNx.Host.Domain.Aggregates.TestItems;
using OdmNx.Host.Domain.Enums;
using OdmNx.Host.Domain.Primitives;
using OdmNx.Host.Domain.ValueObjects;

namespace OdmNx.Host.Domain.Aggregates.Bindings;

/// <summary>
/// 测试项-标准/标准族绑定聚合根：表达 Item × Standard 组合下的额外参数需求、
/// 补充规则集引用、生产者偏好/优先级与生效状态。
/// </summary>
public sealed class TestItemStandardBinding : AuditableAggregateRoot<Guid>
{
    /// <summary>引用字段最大长度。</summary>
    public const int RefMaxLength = 128;

    private readonly List<TestItemParameterRequirement> _extraParameterRequirements = new();
    private readonly List<CapabilityProviderBinding> _capabilityBindings = new();

    private TestItemStandardBinding()
    {
    }

    private TestItemStandardBinding(
        TestItemId testItemId,
        StandardId? standardId,
        StandardFamilyId? standardFamilyId,
        string? supplementRuleSetRef,
        string? producerPreference,
        int? priority,
        ScopeStatus status,
        DateTime? effectiveDateUtc,
        IEnumerable<CapabilityProviderBinding>? capabilityBindings = null)
        : base(Guid.NewGuid())
    {
        SetTargets(testItemId, standardId, standardFamilyId);
        SupplementRuleSetRef = NormalizeOptional(supplementRuleSetRef, "Supplement rule set reference");
        ProducerPreference = NormalizeOptional(producerPreference, "Producer preference");
        Priority = ValidatePriority(priority);
        Status = ValidateEnum(status, "BINDING_STATUS_INVALID");
        EffectiveDateUtc = effectiveDateUtc.HasValue
            ? DateTime.SpecifyKind(effectiveDateUtc.Value, DateTimeKind.Utc)
            : null;
        _capabilityBindings.AddRange(CapabilityProviderBinding.NormalizeBindings(capabilityBindings));
    }

    /// <summary>目标测试项。</summary>
    public TestItemId TestItemId { get; private set; } = null!;

    /// <summary>目标标准（与 StandardFamilyId 二选一）。</summary>
    public StandardId? StandardId { get; private set; }

    /// <summary>目标标准族（与 StandardId 二选一）。</summary>
    public StandardFamilyId? StandardFamilyId { get; private set; }

    /// <summary>补充规则集引用占位（Phase 6 映射到 RuleSetPublication）。</summary>
    public string? SupplementRuleSetRef { get; private set; }

    /// <summary>多生产者冲突时的首选生产作用域标识（可选）。</summary>
    public string? ProducerPreference { get; private set; }

    /// <summary>绑定优先级（可选，>= 0）。</summary>
    public int? Priority { get; private set; }

    /// <summary>生命周期状态。</summary>
    public ScopeStatus Status { get; private set; }

    /// <summary>生效时间（UTC，可选）。</summary>
    public DateTime? EffectiveDateUtc { get; private set; }

    /// <summary>额外参数需求集合（只读视图）。</summary>
    public IReadOnlyList<TestItemParameterRequirement> ExtraParameterRequirements => _extraParameterRequirements.AsReadOnly();

    /// <summary>该绑定声明的能力槽位默认提供者绑定集合，只读视图。</summary>
    public IReadOnlyList<CapabilityProviderBinding> CapabilityBindings => _capabilityBindings.AsReadOnly();

    /// <summary>创建绑定（默认 Draft）。</summary>
    public static TestItemStandardBinding Create(
        TestItemId testItemId,
        StandardId? standardId,
        StandardFamilyId? standardFamilyId,
        string? supplementRuleSetRef = null,
        string? producerPreference = null,
        int? priority = null,
        ScopeStatus status = ScopeStatus.Draft,
        DateTime? effectiveDateUtc = null,
        IEnumerable<CapabilityProviderBinding>? capabilityBindings = null)
    {
        ArgumentNullException.ThrowIfNull(testItemId);
        return new TestItemStandardBinding(
            testItemId,
            standardId,
            standardFamilyId,
            supplementRuleSetRef,
            producerPreference,
            priority,
            status,
            effectiveDateUtc,
            capabilityBindings);
    }

    /// <summary>更新绑定内容（目标二选一与优先级校验）；capabilityBindings 为 null 时保留原绑定。</summary>
    public void Update(
        StandardId? standardId,
        StandardFamilyId? standardFamilyId,
        string? supplementRuleSetRef,
        string? producerPreference,
        int? priority,
        ScopeStatus status,
        DateTime? effectiveDateUtc,
        IEnumerable<CapabilityProviderBinding>? capabilityBindings = null)
    {
        SetTargets(TestItemId, standardId, standardFamilyId);
        SupplementRuleSetRef = NormalizeOptional(supplementRuleSetRef, "Supplement rule set reference");
        ProducerPreference = NormalizeOptional(producerPreference, "Producer preference");
        Priority = ValidatePriority(priority);
        Status = ValidateEnum(status, "BINDING_STATUS_INVALID");
        EffectiveDateUtc = effectiveDateUtc.HasValue
            ? DateTime.SpecifyKind(effectiveDateUtc.Value, DateTimeKind.Utc)
            : null;
        if (capabilityBindings is not null)
        {
            _capabilityBindings.Clear();
            _capabilityBindings.AddRange(CapabilityProviderBinding.NormalizeBindings(capabilityBindings));
        }
    }

    /// <summary>变更绑定状态。</summary>
    public void ChangeStatus(ScopeStatus status)
    {
        Status = ValidateEnum(status, "BINDING_STATUS_INVALID");
    }

    /// <summary>新增或更新额外参数需求（按 ParamName 忽略大小写匹配）。</summary>
    public TestItemParameterRequirement SetRequirement(
        string paramName,
        bool isRequired,
        RequirementMissingPolicy missingPolicy,
        object? defaultValue = null,
        string? sourcePreference = null,
        bool isSealed = false,
        IEnumerable<ParameterSourceKind>? sourcePrecedence = null,
        bool isEligibleAsCondition = true)
    {
        var existing = FindRequirement(paramName);
        if (existing is not null)
        {
            existing.Update(
                isRequired,
                missingPolicy,
                defaultValue,
                sourcePreference,
                isSealed,
                sourcePrecedence,
                isEligibleAsCondition);
            return existing;
        }

        var requirement = new TestItemParameterRequirement(
            paramName,
            isRequired,
            missingPolicy,
            defaultValue,
            sourcePreference,
            isSealed,
            sourcePrecedence,
            isEligibleAsCondition);
        _extraParameterRequirements.Add(requirement);
        return requirement;
    }

    /// <summary>移除额外参数需求；不存在返回 false。</summary>
    public bool RemoveRequirement(string paramName)
    {
        var existing = FindRequirement(paramName);
        return existing is not null && _extraParameterRequirements.Remove(existing);
    }

    /// <summary>按参数名查找额外需求（忽略大小写）。</summary>
    public TestItemParameterRequirement? FindRequirement(string? paramName)
    {
        if (string.IsNullOrWhiteSpace(paramName))
            return null;

        return _extraParameterRequirements.FirstOrDefault(item =>
            string.Equals(item.ParamName, paramName.Trim(), StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>校验标准/标准族二选一。</summary>
    private void SetTargets(TestItemId? testItemId, StandardId? standardId, StandardFamilyId? standardFamilyId)
    {
        if (testItemId is null)
            throw new DomainException("Binding test item is required.", "BINDING_TEST_ITEM_REQUIRED");

        var hasStandard = standardId is not null;
        var hasFamily = standardFamilyId is not null;
        if (hasStandard == hasFamily)
            throw new DomainException(
                "Binding must target exactly one of Standard or StandardFamily.",
                "BINDING_TARGET_INVALID");

        TestItemId = testItemId;
        StandardId = standardId;
        StandardFamilyId = standardFamilyId;
    }

    private static string? NormalizeOptional(string? value, string fieldName)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;

        var trimmed = value.Trim();
        if (trimmed.Length > RefMaxLength)
            throw new DomainException(
                $"{fieldName} length must not exceed {RefMaxLength} characters.",
                "BINDING_TEXT_TOO_LONG");

        return trimmed;
    }

    private static int? ValidatePriority(int? priority)
    {
        if (priority is < 0)
            throw new DomainException("Binding priority must be >= 0.", "BINDING_PRIORITY_INVALID");

        return priority;
    }

    private static TEnum ValidateEnum<TEnum>(TEnum value, string code) where TEnum : struct, Enum
    {
        if (!Enum.IsDefined(value))
            throw new DomainException($"Enum value for {typeof(TEnum).Name} is not defined.", code);

        return value;
    }
}
