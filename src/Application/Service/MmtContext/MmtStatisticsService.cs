using NX_lims_Softlines_Command_System.src.Domain.Aggregeates.MmtContext.ValueObj;

namespace NX_lims_Softlines_Command_System.src.Application.Service.MmtContext;

/// <summary>一次测试全部试样的统计行（最大值 / 最小值 / 平均值 / CV）。</summary>
public sealed record MmtStatisticsBlock(
    int SampleCount,
    MmtSpecimenMetrics Max,
    MmtSpecimenMetrics Min,
    MmtSpecimenMetrics Average,
    MmtSpecimenMetrics Cv);

/// <summary>
/// MMT 统计行 —— 不落库，读时由试样行现算。
/// 最大值/最小值取真值；平均值是全部试样算术平均（0 参与）；CV 的分子只累加非 0 偏离、分母 n−1（n 含 0）。
/// </summary>
public static class MmtStatisticsService
{
    /// <summary>全部试样算一块；空记录不产出统计行。</summary>
    public static IReadOnlyList<MmtStatisticsBlock> Calculate(
        IReadOnlyList<MmtSpecimenMetrics> specimens)
    {
        ArgumentNullException.ThrowIfNull(specimens);

        if (specimens.Count == 0)
            return Array.Empty<MmtStatisticsBlock>();

        var columns = ToColumns(specimens);

        var max = new double[10];
        var min = new double[10];
        var avg = new double[10];
        var cv = new double[10];

        for (var i = 0; i < 10; i++)
        {
            var values = columns[i];
            var mean = values.Sum() / values.Length;

            max[i] = Round(values.Max());
            min[i] = Round(values.Min());
            avg[i] = Round(mean);

            if (mean == 0 || values.Length < 2)
            {
                cv[i] = 0;
                continue;
            }

            var squared = 0.0;
            foreach (var value in values)
            {
                if (value != 0)
                    squared += (value - mean) * (value - mean);
            }

            cv[i] = Round(100.0 * Math.Sqrt(squared / (values.Length - 1)) / mean);
        }

        return new[]
        {
            new MmtStatisticsBlock(
                specimens.Count,
                MmtSpecimenMetrics.FromArray(max),
                MmtSpecimenMetrics.FromArray(min),
                MmtSpecimenMetrics.FromArray(avg),
                MmtSpecimenMetrics.FromArray(cv))
        };
    }

    private static double[][] ToColumns(IReadOnlyList<MmtSpecimenMetrics> specimens)
    {
        var columns = new double[10][];
        for (var i = 0; i < 10; i++)
            columns[i] = new double[specimens.Count];

        for (var r = 0; r < specimens.Count; r++)
        {
            var values = specimens[r].ToArray();
            for (var i = 0; i < 10; i++)
                columns[i][r] = values[i];
        }

        return columns;
    }

    private static double Round(double value) => Math.Round(value, 2);
}
