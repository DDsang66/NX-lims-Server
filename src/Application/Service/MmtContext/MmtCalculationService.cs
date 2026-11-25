using NX_lims_Softlines_Command_System.src.Domain.Aggregeates.MmtContext.ValueObj;

namespace NX_lims_Softlines_Command_System.src.Application.Service.MmtContext;

/// <summary>
/// MMT 指标算法 —— 逐行复刻原软件 PrjMMT 的 6 项公式（见 MainWindow.cs 约 2250–2450 行）。
/// 全程 double；10 项指标在返回前统一 Math.Round(x, 2)，与原软件入库口径一致
/// （统计行与评级都基于这份入库值，因此舍入必须在这里做）。
/// </summary>
public static class MmtCalculationService
{
    /// <summary>浸湿半径档位（原软件 array10/array13）。注意索引 0（1.75）在原算法里取不到。</summary>
    public static readonly IReadOnlyList<double> Radii = new[] { 1.75, 6.75, 11.25, 15.75, 20.25, 24.75, 29.2 };

    /// <summary>吸水速率统计窗口：从浸湿时刻起 20 s</summary>
    private const double RateWindowSeconds = 20.0;

    /// <summary>AOPI 除以 120（固定标称时长）</summary>
    private const double AopiSpanSeconds = 120.0;

    /// <summary>
    /// 逐点半径档位（0–6）= 最高的非零环。原软件在解析每个数据帧时就算好并随点入库
    /// （MainWindow.cs case 91 / case 89），扩散速率的"某档首次出现时刻"依赖这一列。
    /// </summary>
    public static int RadiusLevel(double r1, double r2, double r3, double r4, double r5, double r6)
        => r6 > 0 ? 6
         : r5 > 0 ? 5
         : r4 > 0 ? 4
         : r3 > 0 ? 3
         : r2 > 0 ? 2
         : r1 > 0 ? 1
         : 0;

    public static MmtSpecimenMetrics Calculate(
        IReadOnlyList<MmtCurveSample> top,
        IReadOnlyList<MmtCurveSample> bottom,
        double topCoefficient,
        double bottomCoefficient)
    {
        ArgumentNullException.ThrowIfNull(top);
        ArgumentNullException.ThrowIfNull(bottom);

        var t = CalculateSurface(top, topCoefficient);
        var b = CalculateSurface(bottom, bottomCoefficient);

        var aopi = (b.Area - t.Area) / AopiSpanSeconds;
        var ommc = 0.25 * NormUnit(b.AbsorptionRate, 100.0)
                   + 0.5 * NormOpi(aopi)
                   + 0.25 * NormUnit(b.SpreadingSpeed, 4.0);

        return new MmtSpecimenMetrics(
            Round(t.WettingTime),
            Round(b.WettingTime),
            Round(t.AbsorptionRate),
            Round(b.AbsorptionRate),
            Round(t.MaxWettingRadius),
            Round(b.MaxWettingRadius),
            Round(t.SpreadingSpeed),
            Round(b.SpreadingSpeed),
            Round(aopi),
            Round(ommc));
    }

    private readonly record struct SurfaceResult(
        double WettingTime,
        double AbsorptionRate,
        double MaxWettingRadius,
        double SpreadingSpeed,
        double Area);

    private static SurfaceResult CalculateSurface(IReadOnlyList<MmtCurveSample> rows, double coefficient)
    {
        if (rows.Count == 0)
            return default;

        var count = rows.Count;
        var times = new double[count];
        var sums = new double[count];
        var maxRadius = 0.0;

        for (var i = 0; i < count; i++)
        {
            var row = rows[i];
            times[i] = row.TimeSec;
            sums[i] = row.R1 + row.R2 + row.R3 + row.R4 + row.R5 + row.R6;
            if (row.Radius > maxRadius) maxRadius = row.Radius;
        }

        // 浸湿时间：第一个任一传感器有信号的时刻
        var wettingTime = 0.0;
        for (var i = 0; i < count; i++)
        {
            if (sums[i] > 0)
            {
                wettingTime = times[i];
                break;
            }
        }

        // 吸水速率：一到 20 s 窗口内的平均斜率（只累加含水量 > 0 的点）
        var slopeSum = 0.0;
        var slopeCount = 0;
        for (var n = 1; n < count - 1; n++)
        {
            if (sums[n] > 0 && times[n] - times[n - 1] != 0)
            {
                slopeSum += (sums[n] - sums[n - 1]) * coefficient / (times[n] - times[n - 1]);
                slopeCount++;
            }

            if (times[n] - wettingTime >= Math.Abs(RateWindowSeconds - wettingTime))
                break;
        }

        var absorptionRate = slopeCount != 0 ? slopeSum / slopeCount : 0.0;

        // 最大浸湿半径：看最后一个采样点最高的非零传感器档位
        var last = rows[count - 1];
        var maxWettingRadius =
            last.R6 != 0 ? Radii[6] :
            last.R5 != 0 ? Radii[5] :
            last.R4 != 0 ? Radii[4] :
            last.R3 != 0 ? Radii[3] :
            last.R2 != 0 ? Radii[2] :
            last.R1 == 0 ? 0.0 :
            Radii[1];

        // 扩散速率：相邻半径档位的时间差倒数之和
        var spreadingSpeed = 0.0;
        var levels = (int)maxRadius;
        if (levels >= 2)
        {
            for (var k = 0; k < levels; k++)
            {
                var start = FirstTimeAtRadius(rows, k);
                var end = FirstTimeAtRadius(rows, k + 1);
                var delta = end - start;
                if (delta > 0)
                    spreadingSpeed += (Radii[k + 1] - Radii[k]) / delta;
            }
        }

        // 含水量曲线下面积（梯形积分，只累加含水量 > 0 的点）
        var area = 0.0;
        for (var n = 1; n < count - 1; n++)
        {
            if (sums[n] > 0 && times[n] - times[n - 1] != 0)
                area += (sums[n] + sums[n - 1]) * coefficient * (times[n] - times[n - 1]) / 2.0;
        }

        return new SurfaceResult(wettingTime, absorptionRate, maxWettingRadius, spreadingSpeed, area);
    }

    /// <summary>该半径档位首次出现的时刻；没有该档位记 0（对应原软件空查询）。</summary>
    private static double FirstTimeAtRadius(IReadOnlyList<MmtCurveSample> rows, int radius)
    {
        for (var i = 0; i < rows.Count; i++)
        {
            if (rows[i].Radius == radius)
                return rows[i].TimeSec;
        }

        return 0.0;
    }

    /// <summary>v/upper，达到 upper 记 1，越界记 0（原软件 num72/num74）。</summary>
    private static double NormUnit(double value, double upper)
    {
        if (value >= upper) return 1.0;
        if (value < 0 || value > upper) return 0.0;
        return value / upper;
    }

    /// <summary>(v+50)/450，达到 400 记 1，低于 −50 记 0（原软件 num73）。</summary>
    private static double NormOpi(double value)
    {
        if (value >= 400.0) return 1.0;
        if (value < -50.0 || value > 400.0) return 0.0;
        return (value + 50.0) / 450.0;
    }

    private static double Round(double value) => Math.Round(value, 2);
}
