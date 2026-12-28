using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OdmNx.Host.Infrastructure.Persistence.Converters;

namespace OdmNx.Host.Infrastructure.Persistence;

/// <summary>
/// 宿主新库 EF 模型配置辅助扩展：统一 UTC 时间转换、JSON 字段转换与比较器约定。
/// </summary>
public static class HostModelBuilderExtensions
{
    /// <summary>
    /// 为 DateTime 属性应用 UTC 转换（写入归一化为 UTC，读取标记 UTC Kind）。
    /// </summary>
    public static PropertyBuilder<DateTime> HasUtcConversion(this PropertyBuilder<DateTime> builder)
        => builder.HasConversion(new UtcDateTimeConverter());

    /// <summary>
    /// 为可空 DateTime 属性应用 UTC 转换。
    /// </summary>
    public static PropertyBuilder<DateTime?> HasUtcConversion(this PropertyBuilder<DateTime?> builder)
        => builder.HasConversion(new NullableUtcDateTimeConverter());

    /// <summary>
    /// 为引用类型属性应用 JSON 字符串转换并设置值比较器（支持深拷贝与变更检测）。
    /// </summary>
    public static PropertyBuilder<T> HasJsonConversion<T>(this PropertyBuilder<T> builder)
        where T : class
    {
        builder.HasConversion(HostJsonValueConverters.CreateConverter<T>());
        builder.Metadata.SetValueComparer(HostJsonValueConverters.CreateComparer<T>());
        return builder;
    }
}
