namespace NX_lims_Softlines_Command_System.src.Domain.Aggregeates.MmtContext.Enums;

/// <summary>
/// MMT 测试标准 —— 决定报告模板与评级阈值。
/// 记录头只存 <c>standard_no</c> 原文, 用 <see cref="MmtStandardResolver"/> 反推。
/// </summary>
public enum MmtStandard : byte
{
    /// <summary>AATCC 195（默认, 未知/空标准号也落这里）</summary>
    Aatcc195 = 0,

    /// <summary>GB/T 21655.2</summary>
    Gb21655_2 = 1
}

/// <summary>
/// 标准号字符串 → <see cref="MmtStandard"/>。
/// 历史库里有 GB/T 21655.2 / -2009 / -2019 三种写法, 一律认 21655 子串。
/// </summary>
public static class MmtStandardResolver
{
    public static MmtStandard FromStandardNo(string? standardNo)
        => standardNo != null && standardNo.Contains("21655", StringComparison.OrdinalIgnoreCase)
            ? MmtStandard.Gb21655_2
            : MmtStandard.Aatcc195;
}
