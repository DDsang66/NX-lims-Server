using OdmNx.ParamEngine.Core.Validation;

namespace OdmNx.ParamEngine.Application.Contracts;

/// <summary>
/// 校验问题在交换协议错误响应中的传输模型，对应契约 Schema 的 validationIssue。
/// </summary>
public sealed record ParamEngineErrorIssue(
    string Code,
    string Message,
    string? RuleId = null,
    string? Path = null);

/// <summary>
/// 统一错误响应体中的 error 对象，包含稳定错误码、可读消息、问题列表与可选追踪 Id。
/// </summary>
public sealed record ParamEngineErrorBody
{
    /// <summary>
    /// 构造错误体；未提供 issues 时归一化为空数组，保证序列化结果符合契约 Schema。
    /// </summary>
    public ParamEngineErrorBody(
        string code,
        string message,
        IReadOnlyList<ParamEngineErrorIssue>? issues = null,
        string? traceId = null)
    {
        Code = code;
        Message = message;
        Issues = issues ?? Array.Empty<ParamEngineErrorIssue>();
        TraceId = traceId;
    }

    /// <summary>稳定错误码，取值见 <see cref="ParamEngineErrorCodes"/>。</summary>
    public string Code { get; init; }

    /// <summary>人类可读错误概述。</summary>
    public string Message { get; init; }

    /// <summary>规则集校验失败时的问题列表；其他错误为空数组。</summary>
    public IReadOnlyList<ParamEngineErrorIssue> Issues { get; init; }

    /// <summary>可选的关联追踪 Id，由外壳生成。</summary>
    public string? TraceId { get; init; }
}

/// <summary>
/// 对外交换协议的统一错误响应信封，对应 evaluation-contract.v1 的 errorResponse。
/// </summary>
public sealed record ParamEngineErrorResponse(ParamEngineErrorBody Error)
{
    /// <summary>
    /// 使用错误码与消息创建错误响应，可选附带校验问题与 traceId。
    /// </summary>
    public static ParamEngineErrorResponse Create(
        string code,
        string message,
        IReadOnlyList<ParamEngineErrorIssue>? issues = null,
        string? traceId = null)
        => new(new ParamEngineErrorBody(code, message, issues, traceId));
}

/// <summary>
/// 把进程内异常映射为统一错误响应，供 HTTP 外壳与宿主适配器共用，保证错误码一致。
/// </summary>
public static class EvaluationErrorMapper
{
    /// <summary>
    /// 按异常类型映射错误码：规则集不存在 → RULE_SET_NOT_FOUND；校验失败 → RULE_SET_VALIDATION_FAILED（含 issues）；
    /// 参数非法 → REQUEST_INVALID；其余 → EVALUATION_FAILED。
    /// </summary>
    public static ParamEngineErrorResponse FromException(Exception exception, string? traceId = null)
    {
        ArgumentNullException.ThrowIfNull(exception);

        return exception switch
        {
            RuleSetNotFoundException notFound => ParamEngineErrorResponse.Create(
                ParamEngineErrorCodes.RuleSetNotFound,
                notFound.Message,
                traceId: traceId),

            RuleSetValidationException validation => ParamEngineErrorResponse.Create(
                ParamEngineErrorCodes.RuleSetValidationFailed,
                validation.Message,
                validation.Result.Issues.Select(MapIssue).ToArray(),
                traceId),

            ArgumentException argument => ParamEngineErrorResponse.Create(
                ParamEngineErrorCodes.RequestInvalid,
                argument.Message,
                traceId: traceId),

            _ => ParamEngineErrorResponse.Create(
                ParamEngineErrorCodes.EvaluationFailed,
                "Unexpected error during evaluation.",
                traceId: traceId)
        };
    }

    /// <summary>
    /// 把 Core 校验问题对象映射为协议传输模型。
    /// </summary>
    private static ParamEngineErrorIssue MapIssue(RuleSetValidationIssue issue)
        => new(issue.Code, issue.Message, issue.RuleId, issue.Path);
}
