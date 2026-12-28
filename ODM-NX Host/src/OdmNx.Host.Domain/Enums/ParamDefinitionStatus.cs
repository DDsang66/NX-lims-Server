using System.Text.Json.Serialization;

namespace OdmNx.Host.Domain.Enums;

/// <summary>
/// 参数定义生命周期状态。
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ParamDefinitionStatus
{
    /// <summary>草稿，可编辑。</summary>
    Draft = 1,

    /// <summary>启用，可被需求/规则/套餐引用。</summary>
    Active = 2,

    /// <summary>已废弃，不可再被新配置引用且不可编辑。</summary>
    Deprecated = 3
}
