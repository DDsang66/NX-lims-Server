using OdmNx.Host.Domain.Enums;
using OdmNx.Host.Domain.Primitives;
using OdmNx.Host.Domain.ValueObjects;

namespace OdmNx.Host.Domain.Aggregates.TestItems;

/// <summary>
/// 测试项需求组：把一组参数需求按条件激活（如基础结果组、预洗组、样品模式组）。
/// </summary>
public sealed class RequirementGroup : Entity<Guid>
{
    /// <summary>组 Key 最大长度。</summary>
    public const int GroupKeyMaxLength = 64;

    /// <summary>组展示名最大长度。</summary>
    public const int DisplayNameMaxLength = 256;

    /// <summary>激活条件 JSON 最大长度（Core 条件表达式 AST 占位，由宿主 Application 求值）。</summary>
    public const int ActivationConditionMaxLength = 8000;

    private readonly List<TestItemParameterRequirement> _requirements = new();
    private readonly List<string> _requiredCapabilities = new();

    private RequirementGroup()
    {
    }

    internal RequirementGroup(
        string groupKey,
        string? displayName,
        RequirementGroupRole role,
        string? activationConditionJson,
        IEnumerable<string>? requiredCapabilities = null)
        : base(Guid.NewGuid())
    {
        GroupKey = NormalizeGroupKey(groupKey);
        DisplayName = NormalizeDisplayName(displayName);
        Role = ValidateRole(role);
        ActivationConditionJson = NormalizeActivationCondition(activationConditionJson);
        _requiredCapabilities.AddRange(CapabilityProviderBinding.NormalizeCapabilities(requiredCapabilities));
    }

    /// <summary>组 Key（在测试项内唯一，忽略大小写）。</summary>
    public string GroupKey { get; private set; } = string.Empty;

    /// <summary>展示名（可选）。</summary>
    public string? DisplayName { get; private set; }

    /// <summary>需求组角色。</summary>
    public RequirementGroupRole Role { get; private set; }

    /// <summary>
    /// 条件激活表达式 JSON 的占位存储（复用 Core 条件 AST 序列化，Phase 3 仅保存不执行）。
    /// null 表示始终激活。
    /// </summary>
    public string? ActivationConditionJson { get; private set; }

    /// <summary>本组内参数需求集合（只读视图）。</summary>
    public IReadOnlyList<TestItemParameterRequirement> Requirements => _requirements.AsReadOnly();

    /// <summary>本组激活时所需的能力槽位集合（如 PreWashProcedure），只读视图。</summary>
    public IReadOnlyList<string> RequiredCapabilities => _requiredCapabilities.AsReadOnly();

    /// <summary>
    /// 更新需求组元数据（组 Key 不可修改）；未传入 RequiredCapabilities 时保留原能力集合。
    /// </summary>
    internal void Update(
        string? displayName,
        RequirementGroupRole role,
        string? activationConditionJson,
        IEnumerable<string>? requiredCapabilities = null)
    {
        DisplayName = NormalizeDisplayName(displayName);
        Role = ValidateRole(role);
        ActivationConditionJson = NormalizeActivationCondition(activationConditionJson);
        if (requiredCapabilities is not null)
        {
            _requiredCapabilities.Clear();
            _requiredCapabilities.AddRange(CapabilityProviderBinding.NormalizeCapabilities(requiredCapabilities));
        }
    }

    /// <summary>
    /// 向需求组添加参数需求；同一组内同参数名（忽略大小写）不允许重复。
    /// </summary>
    internal TestItemParameterRequirement AddRequirement(
        string paramName,
        bool isRequired,
        RequirementMissingPolicy missingPolicy,
        object? defaultValue,
        string? sourcePreference,
        bool isSealed = false,
        IEnumerable<ParameterSourceKind>? sourcePrecedence = null,
        bool isEligibleAsCondition = true)
    {
        var normalizedParamName = TestItemParameterRequirement.NormalizeParamName(paramName);
        if (_requirements.Any(item =>
                string.Equals(item.ParamName, normalizedParamName, StringComparison.OrdinalIgnoreCase)))
        {
            throw new DomainException(
                $"Requirement '{normalizedParamName}' already exists in group '{GroupKey}'.",
                "TEST_ITEM_REQUIREMENT_DUPLICATE");
        }

        var requirement = new TestItemParameterRequirement(
            normalizedParamName,
            isRequired,
            missingPolicy,
            defaultValue,
            sourcePreference,
            isSealed,
            sourcePrecedence,
            isEligibleAsCondition);
        _requirements.Add(requirement);
        return requirement;
    }

    /// <summary>
    /// 更新组内已存在的参数需求；不存在时抛出领域异常。
    /// </summary>
    internal TestItemParameterRequirement UpdateRequirement(
        string paramName,
        bool isRequired,
        RequirementMissingPolicy missingPolicy,
        object? defaultValue,
        string? sourcePreference,
        bool? isSealed = null,
        IEnumerable<ParameterSourceKind>? sourcePrecedence = null,
        bool? isEligibleAsCondition = null)
    {
        var requirement = FindRequirement(paramName);
        if (requirement is null)
        {
            throw new DomainException(
                $"Requirement '{paramName}' was not found in group '{GroupKey}'.",
                "TEST_ITEM_REQUIREMENT_NOT_FOUND");
        }

        requirement.Update(
            isRequired,
            missingPolicy,
            defaultValue,
            sourcePreference,
            isSealed,
            sourcePrecedence,
            isEligibleAsCondition);
        return requirement;
    }

    /// <summary>
    /// 从组内移除指定参数需求；不存在时返回 false。
    /// </summary>
    internal bool RemoveRequirement(string paramName)
    {
        var requirement = FindRequirement(paramName);
        return requirement is not null && _requirements.Remove(requirement);
    }

    /// <summary>
    /// 在组内按参数名查找需求（忽略大小写）。
    /// </summary>
    internal TestItemParameterRequirement? FindRequirement(string? paramName)
    {
        if (string.IsNullOrWhiteSpace(paramName))
            return null;

        return _requirements.FirstOrDefault(item =>
            string.Equals(item.ParamName, paramName.Trim(), StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>校验并归一化组 Key。</summary>
    private static string NormalizeGroupKey(string? groupKey)
    {
        if (string.IsNullOrWhiteSpace(groupKey))
            throw new DomainException("Requirement group key must not be empty.", "TEST_ITEM_GROUP_KEY_EMPTY");

        var trimmed = groupKey.Trim();
        if (trimmed.Length > GroupKeyMaxLength)
            throw new DomainException(
                $"Requirement group key length must not exceed {GroupKeyMaxLength} characters.",
                "TEST_ITEM_GROUP_KEY_TOO_LONG");

        return trimmed;
    }

    /// <summary>归一化可选展示名。</summary>
    private static string? NormalizeDisplayName(string? displayName)
    {
        if (string.IsNullOrWhiteSpace(displayName))
            return null;

        var trimmed = displayName.Trim();
        if (trimmed.Length > DisplayNameMaxLength)
            throw new DomainException(
                $"Requirement group display name length must not exceed {DisplayNameMaxLength} characters.",
                "TEST_ITEM_GROUP_DISPLAY_NAME_TOO_LONG");

        return trimmed;
    }

    /// <summary>校验需求组角色枚举合法。</summary>
    private static RequirementGroupRole ValidateRole(RequirementGroupRole role)
    {
        if (!Enum.IsDefined(role))
            throw new DomainException("Requirement group role is not defined.", "TEST_ITEM_GROUP_ROLE_INVALID");

        return role;
    }

    /// <summary>归一化激活条件 JSON 占位文本。</summary>
    private static string? NormalizeActivationCondition(string? activationConditionJson)
    {
        if (string.IsNullOrWhiteSpace(activationConditionJson))
            return null;

        var trimmed = activationConditionJson.Trim();
        if (trimmed.Length > ActivationConditionMaxLength)
            throw new DomainException(
                $"Activation condition JSON length must not exceed {ActivationConditionMaxLength} characters.",
                "TEST_ITEM_GROUP_ACTIVATION_TOO_LONG");

        return trimmed;
    }
}
