namespace OdmNx.Host.Application.Contracts;

/// <summary>
/// 适用性覆盖授权上下文：授权端口据此判断某条运行期强制适用指令是否已获授权。
/// 仅包含中性求值请求、指令与目标键，不携带 CheckListItem/Order 等外部业务类型。
/// </summary>
public sealed record ApplicabilityOverrideAuthorizationContext(
    EvaluationRequest Request,
    ApplicabilityOverrideDirective Directive,
    string TargetKey);

/// <summary>适用性覆盖授权结论（可由外部授权端口返回，也可由调用方断言模式生成）。</summary>
public sealed record ApplicabilityOverrideAuthorization(
    bool IsAuthorized,
    string? AuthorizationReference = null,
    string? AuthorizedBy = null,
    string? AuthorizationMethod = null,
    DateTime? AuthorizedAtUtc = null,
    string? Reason = null);
