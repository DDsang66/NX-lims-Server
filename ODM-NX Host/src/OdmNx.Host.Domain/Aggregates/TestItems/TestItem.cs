using OdmNx.Host.Domain.Enums;
using OdmNx.Host.Domain.Primitives;
using OdmNx.Host.Domain.ValueObjects;

namespace OdmNx.Host.Domain.Aggregates.TestItems;

/// <summary>
/// 测试项聚合根：表达测试能力与输出需求契约。
/// 持有基本信息和需求组；需求项只引用全局参数目录的 ParamName，不重复定义参数 schema。
/// </summary>
public sealed class TestItem : AuditableAggregateRoot<TestItemId>
{
    /// <summary>名称最大长度。</summary>
    public const int NameMaxLength = 256;

    /// <summary>描述最大长度。</summary>
    public const int DescriptionMaxLength = 2000;

    private readonly List<RequirementGroup> _requirementGroups = new();

    private TestItem()
    {
    }

    private TestItem(
        TestItemId id,
        string nameEn,
        string nameChn,
        string? description,
        TestGroup group,
        bool isFeasible,
        TestItemStatus status)
        : base(id)
    {
        NameEn = nameEn;
        NameChn = nameChn;
        Description = description;
        Group = group;
        IsFeasible = isFeasible;
        Status = status;
    }

    /// <summary>英文名称。</summary>
    public string NameEn { get; private set; } = string.Empty;

    /// <summary>中文名称。</summary>
    public string NameChn { get; private set; } = string.Empty;

    /// <summary>描述（可选）。</summary>
    public string? Description { get; private set; }

    /// <summary>测试分组。</summary>
    public TestGroup Group { get; private set; }

    /// <summary>是否在能力范围内。</summary>
    public bool IsFeasible { get; private set; }

    /// <summary>生命周期状态。</summary>
    public TestItemStatus Status { get; private set; }

    /// <summary>需求组集合（只读视图）。</summary>
    public IReadOnlyList<RequirementGroup> RequirementGroups => _requirementGroups.AsReadOnly();

    /// <summary>
    /// 创建测试项（默认状态 Draft）。
    /// </summary>
    public static TestItem Create(
        TestItemId id,
        string nameEn,
        string nameChn,
        string? description,
        TestGroup group,
        bool isFeasible = true,
        TestItemStatus status = TestItemStatus.Draft)
    {
        ArgumentNullException.ThrowIfNull(id);
        ValidateGroup(group);
        ValidateStatus(status);

        return new TestItem(
            id,
            NormalizeRequiredName(nameEn, "NameEn"),
            NormalizeRequiredName(nameChn, "NameChn"),
            NormalizeOptionalDescription(description),
            group,
            isFeasible,
            status);
    }

    /// <summary>
    /// 更新测试项基本信息（标识与需求组不变）。
    /// </summary>
    public void UpdateBasicInfo(
        string nameEn,
        string nameChn,
        string? description,
        TestGroup group,
        bool isFeasible)
    {
        ValidateGroup(group);

        NameEn = NormalizeRequiredName(nameEn, "NameEn");
        NameChn = NormalizeRequiredName(nameChn, "NameChn");
        Description = NormalizeOptionalDescription(description);
        Group = group;
        IsFeasible = isFeasible;
    }

    /// <summary>
    /// 变更生命周期状态。
    /// </summary>
    public void ChangeStatus(TestItemStatus status)
    {
        ValidateStatus(status);
        Status = status;
    }

    /// <summary>
    /// 添加需求组；组 Key 在测试项内必须唯一（忽略大小写）。
    /// </summary>
    public RequirementGroup AddRequirementGroup(
        string groupKey,
        string? displayName = null,
        RequirementGroupRole role = RequirementGroupRole.Result,
        string? activationConditionJson = null,
        IEnumerable<string>? requiredCapabilities = null)
    {
        if (_requirementGroups.Any(group =>
                string.Equals(group.GroupKey, groupKey?.Trim(), StringComparison.OrdinalIgnoreCase)))
        {
            throw new DomainException(
                $"Requirement group '{groupKey}' already exists in test item '{Id.Value}'.",
                "TEST_ITEM_GROUP_DUPLICATE");
        }

        var group = new RequirementGroup(
            groupKey,
            displayName,
            role,
            activationConditionJson,
            requiredCapabilities);
        _requirementGroups.Add(group);
        return group;
    }

    /// <summary>
    /// 更新指定需求组的元数据；requiredCapabilities 为 null 时保留原能力集合。
    /// </summary>
    public RequirementGroup UpdateRequirementGroup(
        string groupKey,
        string? displayName,
        RequirementGroupRole role,
        string? activationConditionJson,
        IEnumerable<string>? requiredCapabilities = null)
    {
        var group = GetRequirementGroup(groupKey);
        group.Update(displayName, role, activationConditionJson, requiredCapabilities);
        return group;
    }

    /// <summary>
    /// 按组 Key 查找需求组（忽略大小写）；不存在返回 null。
    /// </summary>
    public RequirementGroup? FindRequirementGroup(string? groupKey)
    {
        if (string.IsNullOrWhiteSpace(groupKey))
            return null;

        return _requirementGroups.FirstOrDefault(group =>
            string.Equals(group.GroupKey, groupKey.Trim(), StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// 按组 Key 获取需求组；不存在时抛出领域异常。
    /// </summary>
    public RequirementGroup GetRequirementGroup(string groupKey)
    {
        return FindRequirementGroup(groupKey)
            ?? throw new DomainException(
                $"Requirement group '{groupKey}' was not found in test item '{Id.Value}'.",
                "TEST_ITEM_GROUP_NOT_FOUND");
    }

    /// <summary>
    /// 移除指定需求组；不存在返回 false。
    /// </summary>
    public bool RemoveRequirementGroup(string groupKey)
    {
        var group = FindRequirementGroup(groupKey);
        return group is not null && _requirementGroups.Remove(group);
    }

    /// <summary>
    /// 向指定需求组添加参数需求的便捷方法。
    /// </summary>
    public TestItemParameterRequirement AddRequirement(
        string groupKey,
        string paramName,
        bool isRequired = true,
        RequirementMissingPolicy missingPolicy = RequirementMissingPolicy.RequireInput,
        object? defaultValue = null,
        string? sourcePreference = null,
        bool isSealed = false,
        IEnumerable<ParameterSourceKind>? sourcePrecedence = null,
        bool isEligibleAsCondition = true)
        => GetRequirementGroup(groupKey).AddRequirement(
            paramName,
            isRequired,
            missingPolicy,
            defaultValue,
            sourcePreference,
            isSealed,
            sourcePrecedence,
            isEligibleAsCondition);

    /// <summary>
    /// 更新指定需求组内的参数需求。
    /// </summary>
    public TestItemParameterRequirement UpdateRequirement(
        string groupKey,
        string paramName,
        bool isRequired,
        RequirementMissingPolicy missingPolicy,
        object? defaultValue = null,
        string? sourcePreference = null,
        bool? isSealed = null,
        IEnumerable<ParameterSourceKind>? sourcePrecedence = null,
        bool? isEligibleAsCondition = null)
        => GetRequirementGroup(groupKey).UpdateRequirement(
            paramName,
            isRequired,
            missingPolicy,
            defaultValue,
            sourcePreference,
            isSealed,
            sourcePrecedence,
            isEligibleAsCondition);

    /// <summary>
    /// 在指定需求组内新增或更新参数需求（按 ParamName 判断）。
    /// </summary>
    public TestItemParameterRequirement SetRequirement(
        string groupKey,
        string paramName,
        bool isRequired,
        RequirementMissingPolicy missingPolicy,
        object? defaultValue = null,
        string? sourcePreference = null,
        bool isSealed = false,
        IEnumerable<ParameterSourceKind>? sourcePrecedence = null,
        bool isEligibleAsCondition = true)
    {
        var group = GetRequirementGroup(groupKey);
        return group.FindRequirement(paramName) is null
            ? group.AddRequirement(
                paramName,
                isRequired,
                missingPolicy,
                defaultValue,
                sourcePreference,
                isSealed,
                sourcePrecedence,
                isEligibleAsCondition)
            : group.UpdateRequirement(
                paramName,
                isRequired,
                missingPolicy,
                defaultValue,
                sourcePreference,
                isSealed,
                sourcePrecedence,
                isEligibleAsCondition);
    }

    /// <summary>
    /// 从指定需求组移除参数需求；不存在返回 false。
    /// </summary>
    public bool RemoveRequirement(string groupKey, string paramName)
        => GetRequirementGroup(groupKey).RemoveRequirement(paramName);

    /// <summary>校验并归一化必填名称字段。</summary>
    private static string NormalizeRequiredName(string? value, string fieldName)
    {
        if (string.IsNullOrWhiteSpace(value))
            throw new DomainException($"{fieldName} must not be empty.", "TEST_ITEM_NAME_EMPTY");

        var trimmed = value.Trim();
        if (trimmed.Length > NameMaxLength)
            throw new DomainException(
                $"{fieldName} length must not exceed {NameMaxLength} characters.",
                "TEST_ITEM_NAME_TOO_LONG");

        return trimmed;
    }

    /// <summary>归一化可选描述。</summary>
    private static string? NormalizeOptionalDescription(string? description)
    {
        if (string.IsNullOrWhiteSpace(description))
            return null;

        var trimmed = description.Trim();
        if (trimmed.Length > DescriptionMaxLength)
            throw new DomainException(
                $"Description length must not exceed {DescriptionMaxLength} characters.",
                "TEST_ITEM_DESCRIPTION_TOO_LONG");

        return trimmed;
    }

    /// <summary>校验测试分组枚举合法。</summary>
    private static void ValidateGroup(TestGroup group)
    {
        if (!Enum.IsDefined(group))
            throw new DomainException("Test group is not defined.", "TEST_ITEM_GROUP_INVALID");
    }

    /// <summary>校验测试项状态枚举合法。</summary>
    private static void ValidateStatus(TestItemStatus status)
    {
        if (!Enum.IsDefined(status))
            throw new DomainException("Test item status is not defined.", "TEST_ITEM_STATUS_INVALID");
    }
}
