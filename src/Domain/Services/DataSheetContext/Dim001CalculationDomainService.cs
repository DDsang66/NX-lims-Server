using System.Globalization;
using NX_lims_Softlines_Command_System.src.Domain.Contract.Util;
using NX_lims_Softlines_Command_System.src.Domain.Share.DependencyInject;

namespace NX_lims_Softlines_Command_System.src.Domain.Services.DataSheetContext
{
    /// <summary>
    /// DIM_001（Dimensional Stability to Washing）纯计算规则：
    /// - 单行缩率 = (After - Original) / Original * 100（正数伸长，负数收缩）
    /// - 平均值按有效行原始缩率求平均（空值跳过，兼容不同有效行数）
    /// - 显示统一四舍六入五成双（MidpointRounding.ToEven）保留 1 位小数，正数带 "+"
    /// </summary>
    public class Dim001CalculationDomainService : IScopedDependency
    {
        public Dim001SampleResult Calculate(Dim001SampleInput input)
        {
            if (input == null) throw new ArgumentNullException(nameof(input));

            var warpResults = input.WarpRows.Select(CalculateRow).ToList();
            var weftResults = input.WeftRows.Select(CalculateRow).ToList();

            // 平均值使用未修约的原始缩率
            var warpAverage = Average(input.WarpRows.Select(CalculateRaw));
            var weftAverage = Average(input.WeftRows.Select(CalculateRaw));

            return new Dim001SampleResult(
                input.SampleIndex,
                input.SampleName,
                warpResults,
                weftResults,
                warpAverage,
                warpAverage.HasValue ? FormatPercent(warpAverage.Value) : null,
                weftAverage,
                weftAverage.HasValue ? FormatPercent(weftAverage.Value) : null);
        }

        /// <summary>
        /// 四舍六入五成双保留 1 位小数；正数带 "+"，0 显示 "0.0"。
        /// </summary>
        public static string FormatPercent(decimal value)
        {
            var rounded = Math.Round(value, 1, MidpointRounding.ToEven);
            if (rounded == 0m) return "0.0";

            var text = rounded.ToString("0.0", CultureInfo.InvariantCulture);
            return rounded > 0m ? "+" + text : text;
        }

        private static Dim001RowResult CalculateRow(Dim001RowInput row)
        {
            var raw = CalculateRaw(row);
            return new Dim001RowResult(
                row.RowLabel,
                raw,
                raw.HasValue ? FormatPercent(raw.Value) : null);
        }

        private static decimal? CalculateRaw(Dim001RowInput row)
        {
            if (!row.Original.HasValue || !row.AfterWash.HasValue) return null;
            if (row.Original.Value == 0m) return null;

            return (row.AfterWash.Value - row.Original.Value) / row.Original.Value * 100m;
        }

        private static decimal? Average(IEnumerable<decimal?> values)
        {
            var valid = values.Where(v => v.HasValue).Select(v => v!.Value).ToList();
            if (valid.Count == 0) return null;
            return valid.Sum() / valid.Count;
        }
    }
}
