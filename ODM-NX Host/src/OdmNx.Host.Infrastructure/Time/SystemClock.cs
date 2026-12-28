using OdmNx.Host.Application.Interfaces;

namespace OdmNx.Host.Infrastructure.Time;

/// <summary>
/// 基于系统时钟的 <see cref="IClock"/> 实现；宿主统一使用 UTC。
/// </summary>
public sealed class SystemClock : IClock
{
    /// <summary>当前 UTC 时间。</summary>
    public DateTime UtcNow => DateTime.UtcNow;
}
