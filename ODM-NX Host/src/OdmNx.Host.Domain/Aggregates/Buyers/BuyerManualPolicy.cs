using OdmNx.Host.Domain.Enums;
using OdmNx.Host.Domain.Primitives;

namespace OdmNx.Host.Domain.Aggregates.Buyers;

/// <summary>
/// 买家 manual 策略/覆盖规则集引用（owned 实体）：
/// 统一承接 RequirementPolicy / ApplicabilityPolicy / OverrideRuleSet 三类配置引用。
/// 实际规则集发布与解析在 Phase 6/7 接入。
/// </summary>
public sealed class BuyerManualPolicy : Entity<Guid>
{
    private readonly List<string> _targetParameters = new();

    private BuyerManualPolicy()
    {
    }

    internal BuyerManualPolicy(
        string policyKey,
        BuyerManualPolicyType policyType,
        string ruleSetRef,
        string? targetScope,
        IEnumerable<string>? targetParameters,
        bool isEnabled)
        : base(Guid.NewGuid())
    {
        PolicyKey = NormalizePolicyKey(policyKey);
        PolicyType = BuyerValidation.ValidateEnum(policyType, "BUYER_POLICY_TYPE_INVALID");
        RuleSetRef = NormalizeRuleSetRef(ruleSetRef);
        TargetScope = BuyerValidation.NormalizeOptional(
            targetScope,
            BuyerValidation.TargetScopeMaxLength,
            "Target scope",
            "BUYER_POLICY_TARGET_SCOPE_TOO_LONG");
        IsEnabled = isEnabled;
        _targetParameters.AddRange(BuyerValidation.NormalizeTargetParameters(targetParameters));
    }

    /// <summary>策略 Key（买家内唯一，忽略大小写）。</summary>
    public string PolicyKey { get; private set; } = string.Empty;

    /// <summary>策略类型。</summary>
    public BuyerManualPolicyType PolicyType { get; private set; }

    /// <summary>规则集引用（Phase 6 映射为作用域发布快照引用）。</summary>
    public string RuleSetRef { get; private set; } = string.Empty;

    /// <summary>可选目标作用域（如某 TestItem/StandardFamily 的标识）。</summary>
    public string? TargetScope { get; private set; }

    /// <summary>覆盖目标参数集合（仅 OverrideRuleSet 等场景使用），只读视图。</summary>
    public IReadOnlyList<string> TargetParameters => _targetParameters.AsReadOnly();

    /// <summary>是否启用。</summary>
    public bool IsEnabled { get; private set; }

    /// <summary>更新策略内容（PolicyKey 不可变）。</summary>
    internal void Update(
        BuyerManualPolicyType policyType,
        string ruleSetRef,
        string? targetScope,
        IEnumerable<string>? targetParameters,
        bool isEnabled)
    {
        PolicyType = BuyerValidation.ValidateEnum(policyType, "BUYER_POLICY_TYPE_INVALID");
        RuleSetRef = NormalizeRuleSetRef(ruleSetRef);
        TargetScope = BuyerValidation.NormalizeOptional(
            targetScope,
            BuyerValidation.TargetScopeMaxLength,
            "Target scope",
            "BUYER_POLICY_TARGET_SCOPE_TOO_LONG");
        IsEnabled = isEnabled;

        _targetParameters.Clear();
        _targetParameters.AddRange(BuyerValidation.NormalizeTargetParameters(targetParameters));
    }

    /// <summary>校验并归一化策略 Key。</summary>
    private static string NormalizePolicyKey(string? policyKey)
        => BuyerValidation.NormalizeRequired(
            policyKey,
            BuyerValidation.PolicyKeyMaxLength,
            "Policy key",
            "BUYER_POLICY_KEY_EMPTY",
            "BUYER_POLICY_KEY_TOO_LONG");

    /// <summary>校验并归一化规则集引用。</summary>
    private static string NormalizeRuleSetRef(string? ruleSetRef)
        => BuyerValidation.NormalizeRequired(
            ruleSetRef,
            BuyerValidation.RuleSetRefMaxLength,
            "Rule set reference",
            "BUYER_POLICY_RULESET_REF_EMPTY",
            "BUYER_POLICY_RULESET_REF_TOO_LONG");
}
