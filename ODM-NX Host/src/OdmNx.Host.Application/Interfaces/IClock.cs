namespace OdmNx.Host.Application.Interfaces;

/// <summary>
/// 时间抽象端口：应用/基础设施统一通过它获取 UTC 时间，便于测试与审计。
/// </summary>
public interface IClock
{
    /// <summary>当前 UTC 时间。</summary>
    DateTime UtcNow { get; }
}
