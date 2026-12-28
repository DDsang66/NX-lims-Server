using System.Text.Json.Serialization;

namespace OdmNx.Host.Domain.Enums;

/// <summary>规则编写文档的源格式（与 Authoring 层格式对应，Domain 保持独立依赖）。</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum AuthoringSourceFormat
{
    /// <summary>规范 Core RuleSetSnapshot JSON。</summary>
    CanonicalJson = 1,

    /// <summary>结构化 Authoring DTO 模型 JSON。</summary>
    StructuredDtoJson = 2,

    /// <summary>人类友好 DSL 文本。</summary>
    Dsl = 3,

    /// <summary>旧引擎迁移来源（后续可选）。</summary>
    LegacyImported = 4
}
