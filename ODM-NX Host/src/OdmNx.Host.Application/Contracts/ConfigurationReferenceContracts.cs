using System.Text.Json.Serialization;

namespace OdmNx.Host.Application.Contracts;

/// <summary>引用反查资源类型。</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ConfigurationReferenceResourceType
{
    /// <summary>参数定义（按参数名）。</summary>
    Parameter = 1,

    /// <summary>测试项（按 TestItemId）。</summary>
    TestItem = 2,

    /// <summary>标准（按 StandardId）。</summary>
    Standard = 3,

    /// <summary>标准族（按 StandardFamilyId）。</summary>
    StandardFamily = 4,

    /// <summary>设备/程序配置（按 ProcedureProfileId）。</summary>
    ProcedureProfile = 5,

    /// <summary>买家（按 BuyerId）。</summary>
    Buyer = 6,

    /// <summary>规则集发布快照（按发布 Id 或 Reference）。</summary>
    RuleSetPublication = 7,

    /// <summary>规则集引用字符串（按 RuleSetRef 文本）。</summary>
    RuleSetReference = 8
}

/// <summary>引用反查命令。</summary>
public sealed record FindConfigurationReferencesCommand(
    ConfigurationReferenceResourceType ResourceType,
    string ResourceKey);

/// <summary>单条引用边：某配置字段引用了目标资源。</summary>
public sealed record ConfigurationReferenceEdgeDto(
    string SourceType,
    string SourceKey,
    string Field,
    string? Detail = null);

/// <summary>引用反查结果。</summary>
public sealed record ConfigurationReferenceUsageDto(
    string ResourceType,
    string ResourceKey,
    IReadOnlyList<ConfigurationReferenceEdgeDto> Usages);
