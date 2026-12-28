namespace OdmNx.Host.Domain.Primitives;

/// <summary>
/// 领域不变式/业务规则被破坏时抛出的异常。
/// </summary>
public sealed class DomainException : Exception
{
    /// <summary>
    /// 使用消息与可选稳定错误码创建领域异常。
    /// </summary>
    public DomainException(string message, string? code = null)
        : base(message)
    {
        Code = code;
    }

    /// <summary>可选的稳定错误码，供应用层映射为结果错误。</summary>
    public string? Code { get; }
}
