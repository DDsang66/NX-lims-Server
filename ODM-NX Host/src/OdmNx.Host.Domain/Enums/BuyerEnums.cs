using System.Text.Json.Serialization;

namespace OdmNx.Host.Domain.Enums;

/// <summary>
/// 多套餐同时提供同一测试项/参数时的选择策略。
/// 已确认：默认以 ConflictError 暴露，不静默取第一个。
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum PackageSelectionPolicyMode
{
    /// <summary>由用户/订单显式选择某套餐行（最高优先）。</summary>
    ExplicitPick = 1,

    /// <summary>按套餐/套餐行声明优先级选择。</summary>
    Priority = 2,

    /// <summary>配置声明若干套餐行逻辑等价，可去重取一。</summary>
    EquivalentDedupe = 3,

    /// <summary>无法判断时直接暴露冲突（默认）。</summary>
    ConflictError = 4
}

/// <summary>
/// 买家 manual 规则集/策略的类型。
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum BuyerManualPolicyType
{
    /// <summary>需求激活/控制输出策略（RequirementPolicy）。</summary>
    RequirementPolicy = 1,

    /// <summary>适用性/N/A 策略（ApplicabilityPolicy）。</summary>
    ApplicabilityPolicy = 2,

    /// <summary>参数覆盖/字段定制规则集（OverrideRuleSet）。</summary>
    OverrideRuleSet = 3
}
