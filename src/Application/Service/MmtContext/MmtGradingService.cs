using NX_lims_Softlines_Command_System.src.Domain.Aggregeates.MmtContext.Enums;
using NX_lims_Softlines_Command_System.src.Domain.Aggregeates.MmtContext.ValueObj;

namespace NX_lims_Softlines_Command_System.src.Application.Service.MmtContext;

public enum MmtGradeIndicator
{
    WettingTime,
    AbsorptionRate,
    MaxWettedRadius,
    SpreadingSpeed,
    OneWayTransport,
    OverallMoistureManagement
}

/// <summary>评级表一行（表面 + 指标 + 1–5 级）。</summary>
public sealed record MmtGradeRow(MmtSurface Surface, MmtGradeIndicator Indicator, int Grade);

/// <summary>
/// MMT 自动评级 —— 分档阈值照所选标准的报告模板评级表:
/// AATCC 195 见 PHY_AATCC195.docx「Grading Table of all Indices」,
/// GB/T 21655.2 见 PHY_GB21655.2.docx「性能指标」表。
/// 判断沿用原软件 Report.cs 的 if-else 阶梯且严格大于：正好等于阈值留在低一档。
/// 输入是全试样平均值的 2 位小数版（= 详情统计行/报告印出的那个数, 0 参与平均; 不含统计行）。
/// 评级与显示同源, 避免「印 3.00 却给 4 级」的边界错位。
/// 按 double 直接比较（不再做原软件的 float32 转换），
/// AATCC 阈值即字面值，避免 2.99 / 2.90 / 199.99 / -50.01 / 0.80 在 float32 下翻档；
/// GB 模板的档位区间显示为 0.1 步进（如 20.1-120.0）, 阈值取区间真边界（20 / 6 / 3）。
/// 输出顺序亦照原软件：浸水面/渗水面成对，单向传递指数与综合传递指数各出两行（先渗水面后浸水面）。
/// </summary>
public static class MmtGradingService
{
    public static IReadOnlyList<MmtGradeRow> Grade(MmtSpecimenMetrics average, MmtStandard standard)
    {
        ArgumentNullException.ThrowIfNull(average);

        var wtTop = GradeWettingTime(average.WtTop, standard);
        var wtBottom = GradeWettingTime(average.WtBottom, standard);
        var arTop = GradeAbsorptionRate(average.ArTop, standard);
        var arBottom = GradeAbsorptionRate(average.ArBottom, standard);
        var mwrTop = GradeMaxWettedRadius(average.MwrTop);
        var mwrBottom = GradeMaxWettedRadius(average.MwrBottom);
        var ssTop = GradeSpreadingSpeed(average.SsTop, standard);
        var ssBottom = GradeSpreadingSpeed(average.SsBottom, standard);
        var aopi = GradeOneWayTransport(average.Aopi, standard);
        var ommc = GradeOverallMoistureManagement(average.Ommc, standard);

        return new[]
        {
            new MmtGradeRow(MmtSurface.Top, MmtGradeIndicator.WettingTime, wtTop),
            new MmtGradeRow(MmtSurface.Bottom, MmtGradeIndicator.WettingTime, wtBottom),
            new MmtGradeRow(MmtSurface.Top, MmtGradeIndicator.AbsorptionRate, arTop),
            new MmtGradeRow(MmtSurface.Bottom, MmtGradeIndicator.AbsorptionRate, arBottom),
            new MmtGradeRow(MmtSurface.Top, MmtGradeIndicator.MaxWettedRadius, mwrTop),
            new MmtGradeRow(MmtSurface.Bottom, MmtGradeIndicator.MaxWettedRadius, mwrBottom),
            new MmtGradeRow(MmtSurface.Top, MmtGradeIndicator.SpreadingSpeed, ssTop),
            new MmtGradeRow(MmtSurface.Bottom, MmtGradeIndicator.SpreadingSpeed, ssBottom),
            new MmtGradeRow(MmtSurface.Bottom, MmtGradeIndicator.OneWayTransport, aopi),
            new MmtGradeRow(MmtSurface.Top, MmtGradeIndicator.OneWayTransport, aopi),
            new MmtGradeRow(MmtSurface.Bottom, MmtGradeIndicator.OverallMoistureManagement, ommc),
            new MmtGradeRow(MmtSurface.Top, MmtGradeIndicator.OverallMoistureManagement, ommc)
        };
    }

    private static int GradeWettingTime(double value, MmtStandard standard)
    {
        if (standard == MmtStandard.Gb21655_2)
        {
            if (value > 120.00) return 1;
            if (value > 20.00) return 2;
            if (value > 6.00) return 3;
            if (value > 3.00) return 4;
            return 5;
        }

        if (value > 120.00) return 1;
        if (value > 19.99) return 2;
        if (value > 5.00) return 3;
        if (value > 2.99) return 4;
        return 5;
    }

    private static int GradeAbsorptionRate(double value, MmtStandard standard)
    {
        if (standard == MmtStandard.Gb21655_2)
        {
            if (value > 100.00) return 5;
            if (value > 50.00) return 4;
            if (value > 30.00) return 3;
            if (value > 10.00) return 2;
            return 1;
        }

        if (value > 100.00) return 5;
        if (value > 49.00) return 4;
        if (value > 29.00) return 3;
        if (value > 9.00) return 2;
        return 1;
    }

    /// <summary>两标准档位相同（>22 / >17 / >12 / >7）。</summary>
    private static int GradeMaxWettedRadius(double value)
    {
        if (value > 22.00) return 5;
        if (value > 17.00) return 4;
        if (value > 12.00) return 3;
        if (value > 7.00) return 2;
        return 1;
    }

    private static int GradeSpreadingSpeed(double value, MmtStandard standard)
    {
        if (standard == MmtStandard.Gb21655_2)
        {
            if (value > 4.00) return 5;
            if (value > 3.00) return 4;
            if (value > 2.00) return 3;
            if (value > 1.00) return 2;
            return 1;
        }

        if (value > 4.00) return 5;
        if (value > 2.90) return 4;
        if (value > 1.90) return 3;
        if (value > 0.90) return 2;
        return 1;
    }

    private static int GradeOneWayTransport(double value, MmtStandard standard)
    {
        if (standard == MmtStandard.Gb21655_2)
        {
            if (value > 300.00) return 5;
            if (value > 200.00) return 4;
            if (value > 100.00) return 3;
            if (value >= -50.00) return 2;
            return 1;
        }

        if (value > 400.00) return 5;
        if (value > 199.99) return 4;
        if (value > 99.99) return 3;
        if (value > -50.01) return 2;
        return 1;
    }

    private static int GradeOverallMoistureManagement(double value, MmtStandard standard)
    {
        if (standard == MmtStandard.Gb21655_2)
        {
            if (value > 0.80) return 5;
            if (value > 0.60) return 4;
            if (value > 0.40) return 3;
            if (value > 0.20) return 2;
            return 1;
        }

        if (value > 0.80) return 5;
        if (value > 0.59) return 4;
        if (value > 0.39) return 3;
        if (value > 0.19) return 2;
        return 1;
    }
}
