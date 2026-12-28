namespace OdmNx.Host.Application.Contracts;

/// <summary>
/// 应用层统一错误对象：稳定错误码、可读消息与可选详情列表。
/// </summary>
public sealed record ApplicationError
{
    /// <summary>
    /// 创建应用错误；未提供详情时归一化为空数组。
    /// </summary>
    public ApplicationError(string code, string message, IReadOnlyList<string>? details = null)
    {
        if (string.IsNullOrWhiteSpace(code))
            throw new ArgumentException("Error code must not be empty.", nameof(code));

        Code = code;
        Message = message ?? throw new ArgumentNullException(nameof(message));
        Details = details ?? Array.Empty<string>();
    }

    /// <summary>稳定错误码（供程序判断）。</summary>
    public string Code { get; }

    /// <summary>人类可读错误消息。</summary>
    public string Message { get; }

    /// <summary>可选错误详情（如校验问题列表、缺失项列表）。</summary>
    public IReadOnlyList<string> Details { get; }
}

/// <summary>
/// 宿主应用层常用错误码常量。
/// </summary>
public static class HostErrorCodes
{
    /// <summary>请求/输入非法。</summary>
    public const string InvalidRequest = "HOST_INVALID_REQUEST";

    /// <summary>领域规则校验失败。</summary>
    public const string DomainRuleViolation = "HOST_DOMAIN_RULE_VIOLATION";

    /// <summary>目标实体不存在。</summary>
    public const string NotFound = "HOST_NOT_FOUND";

    /// <summary>目标已存在（唯一约束冲突）。</summary>
    public const string AlreadyExists = "HOST_ALREADY_EXISTS";

    /// <summary>配置冲突（如多套餐/多标准/多来源冲突）。</summary>
    public const string ConfigurationConflict = "HOST_CONFIGURATION_CONFLICT";

    /// <summary>配置缺少必要生产者/提供者。</summary>
    public const string MissingProducer = "HOST_MISSING_PRODUCER";

    /// <summary>未预期的内部错误。</summary>
    public const string InternalError = "HOST_INTERNAL_ERROR";
}
