namespace NX_lims_Softlines_Command_System.src.Domain.Aggregeates.MmtContext.ValueObj;

/// <summary>
/// 单个试样的 10 项 MMT 指标（顺序与原软件结果表一致）。
/// 值已按原软件口径四舍五入到 2 位小数后入库；统计行与评级都基于这份入库值。
/// </summary>
public sealed record MmtSpecimenMetrics(
    double WtTop,
    double WtBottom,
    double ArTop,
    double ArBottom,
    double MwrTop,
    double MwrBottom,
    double SsTop,
    double SsBottom,
    double Aopi,
    double Ommc)
{
    public static readonly MmtSpecimenMetrics Zero = new(0, 0, 0, 0, 0, 0, 0, 0, 0, 0);

    /// <summary>按结果表列序展开（0..9）。</summary>
    public double[] ToArray() => new[]
    {
        WtTop, WtBottom, ArTop, ArBottom, MwrTop, MwrBottom, SsTop, SsBottom, Aopi, Ommc
    };

    /// <summary>按结果表列序组装。</summary>
    public static MmtSpecimenMetrics FromArray(IReadOnlyList<double> values)
    {
        if (values.Count != 10)
            throw new ArgumentException("MMT 指标必须恰好 10 项", nameof(values));

        return new MmtSpecimenMetrics(
            values[0], values[1], values[2], values[3], values[4],
            values[5], values[6], values[7], values[8], values[9]);
    }
}
