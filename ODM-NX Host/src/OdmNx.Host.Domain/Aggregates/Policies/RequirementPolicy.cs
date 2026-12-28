using OdmNx.Host.Domain.Enums;
using OdmNx.Host.Domain.Primitives;

namespace OdmNx.Host.Domain.Aggregates.Policies;

/// <summary>
/// 需求策略聚合根：把某个作用域（如 TestItem / BuyerManual）关联到一份已发布规则集快照，
/// 该规则集用于产出控制输出（如 RequiresPreWash / SampleMode / WashProvider）。
/// 实际规则集内容由 RuleSetPublication 承载。
/// </summary>
public sealed class RequirementPolicy : AuditableAggregateRoot<Guid>
{
    private RequirementPolicy()
    {
    }

    private RequirementPolicy(
        string policyKey,
        RuleSetScopeType scopeType,
        string? scopeKey,
        Guid ruleSetPublicationId,
        bool isEnabled)
        : base(Guid.NewGuid())
    {
        PolicyKey = PolicyValidation.NormalizeRequired(
            policyKey,
            PolicyValidation.PolicyKeyMaxLength,
            "Policy key",
            "REQUIREMENT_POLICY_KEY_EMPTY",
            "REQUIREMENT_POLICY_KEY_TOO_LONG");
        ScopeType = PolicyValidation.ValidateEnum(scopeType, "REQUIREMENT_POLICY_SCOPE_TYPE_INVALID");
        if (ScopeType is not (RuleSetScopeType.Global or RuleSetScopeType.TestItem or RuleSetScopeType.Buyer))
        {
            throw new DomainException(
                "Requirement policy only supports Global, TestItem and Buyer scopes.",
                "REQUIREMENT_POLICY_SCOPE_TYPE_UNSUPPORTED");
        }

        ScopeKey = PolicyValidation.NormalizeScopeKey(scopeType, scopeKey);
        RuleSetPublicationId = ValidatePublicationId(ruleSetPublicationId);
        IsEnabled = isEnabled;
        Status = ScopeStatus.Draft;
    }

    /// <summary>策略 Key（作用域内唯一，忽略大小写）。</summary>
    public string PolicyKey { get; private set; } = string.Empty;

    /// <summary>策略作用域类型。</summary>
    public RuleSetScopeType ScopeType { get; private set; }

    /// <summary>策略作用域 Key（Global 为空字符串）。</summary>
    public string ScopeKey { get; private set; } = string.Empty;

    /// <summary>关联的规则集发布入口 Id。</summary>
    public Guid RuleSetPublicationId { get; private set; }

    /// <summary>是否启用。</summary>
    public bool IsEnabled { get; private set; }

    /// <summary>生命周期状态。</summary>
    public ScopeStatus Status { get; private set; }

    /// <summary>创建需求策略（默认 Draft）。</summary>
    public static RequirementPolicy Create(
        string policyKey,
        RuleSetScopeType scopeType,
        string? scopeKey,
        Guid ruleSetPublicationId,
        bool isEnabled = true)
        => new(policyKey, scopeType, scopeKey, ruleSetPublicationId, isEnabled);

    /// <summary>更新关联规则集与启用状态（PolicyKey/ScopeType/ScopeKey 不可变）。</summary>
    public void Update(Guid ruleSetPublicationId, bool isEnabled)
    {
        RuleSetPublicationId = ValidatePublicationId(ruleSetPublicationId);
        IsEnabled = isEnabled;
    }

    /// <summary>变更策略状态。</summary>
    public void ChangeStatus(ScopeStatus status)
    {
        Status = PolicyValidation.ValidateEnum(status, "REQUIREMENT_POLICY_STATUS_INVALID");
    }

    private static Guid ValidatePublicationId(Guid id)
    {
        if (id == Guid.Empty)
            throw new DomainException("Rule set publication id is required.", "REQUIREMENT_POLICY_PUBLICATION_REQUIRED");
        return id;
    }
}
