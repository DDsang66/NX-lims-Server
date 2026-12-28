using System.Text.Json.Serialization;

namespace OdmNx.Host.Domain.Enums;

/// <summary>
/// 全局参数目录声明的抽象值类型（不是特定运行时 CLR 类型名）。
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ParamValueType
{
    /// <summary>字符串。</summary>
    String = 1,

    /// <summary>数值（decimal 语义）。</summary>
    Number = 2,

    /// <summary>布尔值。</summary>
    Boolean = 3,

    /// <summary>日期/时间（统一按 UTC 或 ISO-8601 语义使用）。</summary>
    Date = 4,

    /// <summary>列表/集合。</summary>
    List = 5,

    /// <summary>对象/结构化值。</summary>
    Object = 6
}
