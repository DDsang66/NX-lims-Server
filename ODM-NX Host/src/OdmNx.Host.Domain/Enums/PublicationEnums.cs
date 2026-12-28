using System.Text.Json.Serialization;

namespace OdmNx.Host.Domain.Enums;

/// <summary>
/// 规则集发布/策略作用域类型。
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum RuleSetScopeType
{
    /// <summary>全局作用域。</summary>
    Global = 1,

    /// <summary>标准族作用域。</summary>
    StandardFamily = 2,

    /// <summary>标准作用域。</summary>
    Standard = 3,

    /// <summary>测试项作用域（TestItem 补充规则集）。</summary>
    TestItem = 4,

    /// <summary>买家作用域。</summary>
    Buyer = 5,

    /// <summary>买家套餐行作用域（BuyerPackageItem）。</summary>
    BuyerPackageItem = 6,

    /// <summary>测试项-标准绑定作用域。</summary>
    TestItemStandardBinding = 7,

    /// <summary>设备/程序配置作用域（ProcedureProfile）。</summary>
    ProcedureProfile = 8
}

/// <summary>
/// 规则集发布生命周期状态。
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum RuleSetPublicationStatus
{
    /// <summary>草稿，可修改内容。</summary>
    Draft = 1,

    /// <summary>已发布，内容不可变。</summary>
    Published = 2,

    /// <summary>当前作用域启用版本。</summary>
    Active = 3,

    /// <summary>已归档。</summary>
    Archived = 4
}

/// <summary>
/// 适用性策略（ApplicabilityPolicy）的判定对象类型。
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ApplicabilityTargetType
{
    /// <summary>测试项。</summary>
    TestItem = 1,

    /// <summary>标准。</summary>
    Standard = 2,

    /// <summary>需求组。</summary>
    RequirementGroup = 3,

    /// <summary>参数。</summary>
    Parameter = 4
}

/// <summary>
/// 适用性策略 outcome。
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ApplicabilityOutcome
{
    /// <summary>适用。</summary>
    Applicable = 1,

    /// <summary>不适用（N/A）。</summary>
    NotApplicable = 2
}
