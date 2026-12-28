using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace OdmNx.Host.Infrastructure.Persistence.Converters;

/// <summary>
/// 非空 UTC DateTime 的 EF 值转换器：写入时归一化为 UTC，读取时标记为 UTC Kind。
/// </summary>
public sealed class UtcDateTimeConverter : ValueConverter<DateTime, DateTime>
{
    /// <summary>创建 UTC DateTime 转换器。</summary>
    public UtcDateTimeConverter()
        : base(
            value => Normalize(value),
            value => DateTime.SpecifyKind(value, DateTimeKind.Utc))
    {
    }

    /// <summary>
    /// 把 DateTime 归一化为 UTC（Local 转 UTC，Unspecified 视为 UTC）。
    /// </summary>
    internal static DateTime Normalize(DateTime value)
        => value.Kind == DateTimeKind.Local
            ? value.ToUniversalTime()
            : DateTime.SpecifyKind(value, DateTimeKind.Utc);
}

/// <summary>
/// 可空 UTC DateTime 的 EF 值转换器：保留 null，非空值按 UTC 归一化/标记。
/// </summary>
public sealed class NullableUtcDateTimeConverter : ValueConverter<DateTime?, DateTime?>
{
    /// <summary>创建可空 UTC DateTime 转换器。</summary>
    public NullableUtcDateTimeConverter()
        : base(
            value => value.HasValue ? UtcDateTimeConverter.Normalize(value.Value) : null,
            value => value.HasValue ? DateTime.SpecifyKind(value.Value, DateTimeKind.Utc) : null)
    {
    }
}
