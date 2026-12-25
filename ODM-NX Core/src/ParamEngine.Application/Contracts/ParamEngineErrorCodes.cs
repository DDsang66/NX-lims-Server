namespace OdmNx.ParamEngine.Application.Contracts;

/// <summary>
/// 外部交换协议使用的稳定错误码，供进程内宿主适配器与 HTTP 外壳映射到统一错误响应。
/// </summary>
public static class ParamEngineErrorCodes
{
    /// <summary>请求格式/参数非法（例如无法反序列化或缺少必要字段）。</summary>
    public const string RequestInvalid = "REQUEST_INVALID";

    /// <summary>找不到指定版本或 active 的已发布规则集。</summary>
    public const string RuleSetNotFound = "RULE_SET_NOT_FOUND";

    /// <summary>规则集静态校验失败，错误响应应携带 issues 列表。</summary>
    public const string RuleSetValidationFailed = "RULE_SET_VALIDATION_FAILED";

    /// <summary>求值过程中的未预期内部错误。</summary>
    public const string EvaluationFailed = "EVALUATION_FAILED";
}

/// <summary>
/// 找不到已发布规则集时抛出的异常；继承 <see cref="InvalidOperationException"/> 以保持旧调用方兼容。
/// </summary>
public sealed class RuleSetNotFoundException : InvalidOperationException
{
    /// <summary>
    /// 使用请求的规则集版本创建异常；<paramref name="requestedVersion"/> 为 null 表示查找 active 版本。
    /// </summary>
    public RuleSetNotFoundException(string? requestedVersion)
        : base($"No published rule set was found for version '{requestedVersion ?? "<active>"}'.")
    {
        RequestedVersion = requestedVersion;
    }

    /// <summary>请求中指定的规则集版本；null 表示请求 active 版本。</summary>
    public string? RequestedVersion { get; }
}
