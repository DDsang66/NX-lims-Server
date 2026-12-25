namespace OdmNx.ParamEngine.Core.Expressions;

/// <summary>
/// 内置函数目录：集中维护 v1 白名单函数名与参数个数约束，
/// 供求值器与静态校验器共享，避免两处白名单漂移。
/// 所有内置函数都必须是确定性的：不读取系统时间、随机数或环境区域设置。
/// </summary>
public static class BuiltinFunctions
{
    private static readonly IReadOnlyDictionary<string, (int MinArgs, int MaxArgs)> ArityTable =
        new Dictionary<string, (int MinArgs, int MaxArgs)>(StringComparer.OrdinalIgnoreCase)
        {
            // 数值
            ["abs"] = (1, 1),
            ["round"] = (1, 2),
            ["floor"] = (1, 1),
            ["ceiling"] = (1, 1),
            ["min"] = (1, int.MaxValue),
            ["max"] = (1, int.MaxValue),
            ["sum"] = (1, int.MaxValue),
            ["avg"] = (1, int.MaxValue),

            // 字符串
            ["trim"] = (1, 1),
            ["upper"] = (1, 1),
            ["lower"] = (1, 1),
            ["len"] = (1, 1),
            ["length"] = (1, 1),
            ["concat"] = (0, int.MaxValue),
            ["replace"] = (3, 4),
            ["join"] = (2, 2),
            ["split"] = (2, 2),
            ["substring"] = (2, 3),
            ["regexextract"] = (2, 4),

            // 集合
            ["count"] = (1, 1),
            ["distinct"] = (1, 1),
            ["first"] = (1, 1),
            ["last"] = (1, 1),
            ["union"] = (2, 2),
            ["intersect"] = (2, 2),

            // 类型转换
            ["tostring"] = (1, 1),
            ["todecimal"] = (1, 1),
            ["toint"] = (1, 1),
            ["todate"] = (1, 2),
            ["coalesce"] = (0, int.MaxValue),

            // 日期/时间（基于传入值计算，不提供 now/today 等非确定性函数）
            ["dateadd"] = (3, 3),
            ["datediff"] = (3, 3),
            ["datepart"] = (2, 2),
            ["formatdate"] = (2, 2)
        };

    /// <summary>
    /// 返回全部内置函数名（不含别名大小写变体），用于文档生成与测试断言。
    /// </summary>
    public static IReadOnlyCollection<string> Names => ArityTable.Keys.ToArray();

    /// <summary>
    /// 把函数名规范化为小写去空白形式；null/空白返回空字符串。
    /// </summary>
    public static string NormalizeName(string? name)
        => string.IsNullOrWhiteSpace(name) ? string.Empty : name.Trim().ToLowerInvariant();

    /// <summary>
    /// 判断函数名是否在白名单内，并返回允许的参数个数范围。
    /// </summary>
    public static bool TryGetArity(string? name, out int minArgs, out int maxArgs)
    {
        var normalized = NormalizeName(name);
        if (ArityTable.TryGetValue(normalized, out var arity))
        {
            minArgs = arity.MinArgs;
            maxArgs = arity.MaxArgs;
            return true;
        }

        minArgs = 0;
        maxArgs = 0;
        return false;
    }
}
