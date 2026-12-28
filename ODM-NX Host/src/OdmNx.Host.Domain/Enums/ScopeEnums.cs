using System.Text.Json.Serialization;

namespace OdmNx.Host.Domain.Enums;

/// <summary>
/// 作用域配置生命周期状态（沿用旧宿主状态语义）。
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ScopeStatus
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
