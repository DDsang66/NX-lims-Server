using OdmNx.Host.Application.Contracts;
using OdmNx.Host.Application.Interfaces;

namespace OdmNx.Host.Application.Services;

/// <summary>
/// 默认调用方断言授权实现：仅适用于进程内受信组合根/适配器。
/// 要求调用方显式传入 IsAuthorized=true 且 AuthorizationReference 非空；
/// 外部 HTTP/独立调用方应替换为真实权限校验实现。
/// </summary>
public sealed class CallerAssertionApplicabilityOverrideAuthorizer : IApplicabilityOverrideAuthorizer
{
    private readonly IClock? _clock;

    /// <summary>注入可选时钟用于记录授权时间。</summary>
    public CallerAssertionApplicabilityOverrideAuthorizer(IClock? clock = null)
    {
        _clock = clock;
    }

    /// <inheritdoc />
    public Task<Result<ApplicabilityOverrideAuthorization>> AuthorizeAsync(
        ApplicabilityOverrideAuthorizationContext context,
        CancellationToken cancellationToken = default)
    {
        if (context is null)
        {
            return Task.FromResult(Result<ApplicabilityOverrideAuthorization>.Fail(
                HostErrorCodes.InvalidRequest,
                "Applicability override authorization context is required."));
        }

        if (!context.Directive.IsAuthorized)
        {
            return Task.FromResult(Result<ApplicabilityOverrideAuthorization>.Ok(
                new ApplicabilityOverrideAuthorization(
                    false,
                    Reason: "Caller assertion is not authorized.")));
        }

        var reference = context.Directive.AuthorizationReference?.Trim();
        if (string.IsNullOrWhiteSpace(reference))
        {
            return Task.FromResult(Result<ApplicabilityOverrideAuthorization>.Ok(
                new ApplicabilityOverrideAuthorization(
                    false,
                    Reason: "AuthorizationReference is required when using caller authorization assertion.")));
        }

        return Task.FromResult(Result<ApplicabilityOverrideAuthorization>.Ok(
            new ApplicabilityOverrideAuthorization(
                true,
                reference,
                AuthorizedBy: null,
                AuthorizationMethod: "CallerAssertion",
                AuthorizedAtUtc: _clock?.UtcNow)));
    }
}
