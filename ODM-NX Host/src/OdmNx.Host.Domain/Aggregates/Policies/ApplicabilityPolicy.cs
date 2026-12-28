using OdmNx.Host.Domain.Enums;
using OdmNx.Host.Domain.Primitives;

namespace OdmNx.Host.Domain.Aggregates.Policies;

/// <summary>
/// 适用性策略聚合根：以 Core 条件表达式判断某目标是否适用（N/A），
/// 保存静态条件 JSON、结果 Outcome、原因码与版本信息；条件 JSON 合法性由应用层用 Core 校验器验证。
/// </summary>
public sealed class ApplicabilityPolicy : AuditableAggregateRoot<Guid>
{
    /// <summary>条件 JSON 最大长度。</summary>
    public const int ConditionJsonMaxLength = 8000;

    /// <summary>目标 Key 最大长度。</summary>
    public const int TargetKeyMaxLength = 128;

    /// <summary>原因码最大长度。</summary>
    public const int ReasonCodeMaxLength = 64;

    /// <summary>原因说明最大长度。</summary>
    public const int ReasonTextMaxLength = 1000;

    /// <summary>版本号最大长度。</summary>
    public const int VersionMaxLength = 64;

    private ApplicabilityPolicy()
    {
    }

    private ApplicabilityPolicy(
        string policyKey,
        RuleSetScopeType scopeType,
        string? scopeKey,
        ApplicabilityTargetType targetType,
        string? targetKey,
        string conditionJson,
        ApplicabilityOutcome outcome,
        string reasonCode,
        string? reasonText,
        string version)
        : base(Guid.NewGuid())
    {
        PolicyKey = PolicyValidation.NormalizeRequired(
            policyKey,
            PolicyValidation.PolicyKeyMaxLength,
            "Policy key",
            "APPLICABILITY_POLICY_KEY_EMPTY",
            "APPLICABILITY_POLICY_KEY_TOO_LONG");
        ScopeType = PolicyValidation.ValidateEnum(scopeType, "APPLICABILITY_POLICY_SCOPE_TYPE_INVALID");
        if (ScopeType == RuleSetScopeType.ProcedureProfile)
        {
            throw new DomainException(
                "Applicability policy does not support ProcedureProfile scope.",
                "APPLICABILITY_POLICY_SCOPE_TYPE_UNSUPPORTED");
        }

        ScopeKey = PolicyValidation.NormalizeScopeKey(scopeType, scopeKey);
        TargetType = PolicyValidation.ValidateEnum(targetType, "APPLICABILITY_POLICY_TARGET_TYPE_INVALID");
        TargetKey = PolicyValidation.NormalizeOptional(
            targetKey,
            TargetKeyMaxLength,
            "Target key",
            "APPLICABILITY_POLICY_TARGET_KEY_TOO_LONG");
        ConditionJson = NormalizeConditionJson(conditionJson);
        Outcome = PolicyValidation.ValidateEnum(outcome, "APPLICABILITY_POLICY_OUTCOME_INVALID");
        ReasonCode = PolicyValidation.NormalizeRequired(
            reasonCode,
            ReasonCodeMaxLength,
            "Reason code",
            "APPLICABILITY_POLICY_REASON_CODE_EMPTY",
            "APPLICABILITY_POLICY_REASON_CODE_TOO_LONG");
        ReasonText = PolicyValidation.NormalizeOptional(
            reasonText,
            ReasonTextMaxLength,
            "Reason text",
            "APPLICABILITY_POLICY_REASON_TEXT_TOO_LONG");
        Version = string.IsNullOrWhiteSpace(version)
            ? "1.0"
            : PolicyValidation.NormalizeRequired(
                version,
                VersionMaxLength,
                "Version",
                "APPLICABILITY_POLICY_VERSION_EMPTY",
                "APPLICABILITY_POLICY_VERSION_TOO_LONG");
        Status = ScopeStatus.Draft;
    }

    /// <summary>策略 Key（作用域/版本内唯一）。</summary>
    public string PolicyKey { get; private set; } = string.Empty;

    /// <summary>策略作用域类型。</summary>
    public RuleSetScopeType ScopeType { get; private set; }

    /// <summary>策略作用域 Key。</summary>
    public string ScopeKey { get; private set; } = string.Empty;

    /// <summary>判定目标类型。</summary>
    public ApplicabilityTargetType TargetType { get; private set; }

    /// <summary>目标对象 Key（可选）。</summary>
    public string? TargetKey { get; private set; }

    /// <summary>Core 条件节点序列化 JSON。</summary>
    public string ConditionJson { get; private set; } = string.Empty;

    /// <summary>命中时结论。</summary>
    public ApplicabilityOutcome Outcome { get; private set; }

    /// <summary>稳定原因码（如 STANDARD_SCOPE_EXCLUDED / BUYER_MANUAL_EXCLUSION）。</summary>
    public string ReasonCode { get; private set; } = string.Empty;

    /// <summary>可读原因说明（可选）。</summary>
    public string? ReasonText { get; private set; }

    /// <summary>策略版本号（默认 "1.0"）。</summary>
    public string Version { get; private set; } = "1.0";

    /// <summary>生命周期状态。</summary>
    public ScopeStatus Status { get; private set; }

    /// <summary>创建适用性策略（默认 Draft）。</summary>
    public static ApplicabilityPolicy Create(
        string policyKey,
        RuleSetScopeType scopeType,
        string? scopeKey,
        ApplicabilityTargetType targetType,
        string? targetKey,
        string conditionJson,
        ApplicabilityOutcome outcome,
        string reasonCode,
        string? reasonText = null,
        string? version = null)
        => new(
            policyKey,
            scopeType,
            scopeKey,
            targetType,
            targetKey,
            conditionJson,
            outcome,
            reasonCode,
            reasonText,
            version ?? "1.0");

    /// <summary>更新策略内容（PolicyKey/Scope/Version 不可变）。</summary>
    public void Update(
        ApplicabilityTargetType targetType,
        string? targetKey,
        string conditionJson,
        ApplicabilityOutcome outcome,
        string reasonCode,
        string? reasonText)
    {
        TargetType = PolicyValidation.ValidateEnum(targetType, "APPLICABILITY_POLICY_TARGET_TYPE_INVALID");
        TargetKey = PolicyValidation.NormalizeOptional(
            targetKey,
            TargetKeyMaxLength,
            "Target key",
            "APPLICABILITY_POLICY_TARGET_KEY_TOO_LONG");
        ConditionJson = NormalizeConditionJson(conditionJson);
        Outcome = PolicyValidation.ValidateEnum(outcome, "APPLICABILITY_POLICY_OUTCOME_INVALID");
        ReasonCode = PolicyValidation.NormalizeRequired(
            reasonCode,
            ReasonCodeMaxLength,
            "Reason code",
            "APPLICABILITY_POLICY_REASON_CODE_EMPTY",
            "APPLICABILITY_POLICY_REASON_CODE_TOO_LONG");
        ReasonText = PolicyValidation.NormalizeOptional(
            reasonText,
            ReasonTextMaxLength,
            "Reason text",
            "APPLICABILITY_POLICY_REASON_TEXT_TOO_LONG");
    }

    /// <summary>变更策略状态。</summary>
    public void ChangeStatus(ScopeStatus status)
    {
        Status = PolicyValidation.ValidateEnum(status, "APPLICABILITY_POLICY_STATUS_INVALID");
    }

    private static string NormalizeConditionJson(string? conditionJson)
    {
        if (string.IsNullOrWhiteSpace(conditionJson))
            throw new DomainException("Condition JSON must not be empty.", "APPLICABILITY_POLICY_CONDITION_EMPTY");

        var trimmed = conditionJson.Trim();
        if (trimmed.Length > ConditionJsonMaxLength)
            throw new DomainException(
                $"Condition JSON length must not exceed {ConditionJsonMaxLength} characters.",
                "APPLICABILITY_POLICY_CONDITION_TOO_LONG");

        return trimmed;
    }
}
