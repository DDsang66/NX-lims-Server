using OdmNx.Host.Application.Contracts;

namespace OdmNx.Host.Application.Interfaces;

/// <summary>
/// 适用性覆盖授权端口：由外层组合根决定如何校验订单/人工覆盖凭证（角色、订单、外部授权服务等）。
/// 注册该端口后，Host 以端口结论为准，不再信任请求体中的 IsAuthorized 布尔值。
/// </summary>
public interface IApplicabilityOverrideAuthorizer
{
    /// <summary>校验一条运行期强制适用指令是否已获授权。</summary>
    Task<Result<ApplicabilityOverrideAuthorization>> AuthorizeAsync(
        ApplicabilityOverrideAuthorizationContext context,
        CancellationToken cancellationToken = default);
}
