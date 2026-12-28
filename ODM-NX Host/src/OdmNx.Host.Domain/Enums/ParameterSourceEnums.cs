using System.Text.Json.Serialization;

namespace OdmNx.Host.Domain.Enums;

/// <summary>参数来源类别（用于需求级 SourcePrecedence 配置，与 DAG 执行 Stage 独立）。</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ParameterSourceKind
{
    /// <summary>请求/订单输入。</summary>
    RequestInput = 1,

    /// <summary>控制策略规则层。</summary>
    ControlRule = 2,

    /// <summary>买家 manual 覆盖层。</summary>
    BuyerManualOverride = 3,

    /// <summary>套餐行规则层。</summary>
    BuyerPackageRule = 4,

    /// <summary>标准/标准族/能力提供者规则层。</summary>
    StandardRule = 5,

    /// <summary>绑定补充规则层。</summary>
    SupplementRule = 6,

    /// <summary>需求默认值。</summary>
    RequirementDefault = 7
}
