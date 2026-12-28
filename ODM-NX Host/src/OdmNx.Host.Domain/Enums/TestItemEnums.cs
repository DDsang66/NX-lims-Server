using System.Text.Json.Serialization;

namespace OdmNx.Host.Domain.Enums;

/// <summary>
/// 测试项分组（对应旧宿主 TestGroup 语义）。
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum TestGroup
{
    /// <summary>物理性能。</summary>
    Physics = 1,

    /// <summary>湿摩擦/水洗类。</summary>
    Wet = 2,

    /// <summary>阻燃类。</summary>
    Flame = 3,

    /// <summary>纤维成分类。</summary>
    Fiber = 4,

    /// <summary>化学类。</summary>
    Chemistry = 5
}

/// <summary>
/// 测试项生命周期状态（沿用旧宿主状态语义）。
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum TestItemStatus
{
    /// <summary>草稿。</summary>
    Draft = 1,

    /// <summary>现行。</summary>
    Active = 2,

    /// <summary>废止。</summary>
    Deprecated = 3,

    /// <summary>被替代。</summary>
    Superseded = 4,

    /// <summary>待定。</summary>
    Pending = 5,

    /// <summary>归档。</summary>
    Archived = 6
}

/// <summary>
/// 需求组角色：描述该组需求在测试项中的职责。
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum RequirementGroupRole
{
    /// <summary>结果类参数需求。</summary>
    Result = 1,

    /// <summary>准备/预处理类参数需求（如洗涤说明字段）。</summary>
    Preparation = 2,

    /// <summary>人工/样品输入类参数需求。</summary>
    Input = 3,

    /// <summary>其他。</summary>
    Other = 4
}

/// <summary>
/// 参数需求缺失时的处理策略。
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum RequirementMissingPolicy
{
    /// <summary>要求人工/外部输入补齐。</summary>
    RequireInput = 1,

    /// <summary>由测试项补充规则集（Supplement）生成。</summary>
    UseSupplementRule = 2,

    /// <summary>使用需求定义中的常量默认值。</summary>
    UseDefault = 3,

    /// <summary>缺失即视为校验失败。</summary>
    FailValidation = 4
}
