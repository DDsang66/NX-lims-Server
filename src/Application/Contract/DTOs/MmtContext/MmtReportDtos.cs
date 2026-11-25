namespace NX_lims_Softlines_Command_System.src.Application.Contract.DTOs.MmtContext;

// ============================================================
// MMT 报告（POST api/Mmt/report）—— 请求 + docx 引擎填充模型。
//
// 请求只带记录 Id 与人工填写的报告号: 数值/评级一律由后端按记录重算,
// 前端显示值不回传(防止前端脏数据进报告)。
// 填充模型的数值在 Application 层算好并四舍五入到 2 位, 引擎只负责落格。
// ============================================================

/// <summary>生成 MMT 报告：记录 Id + 报告号（五段式, 与干燥速率页一致, 人工输入）。</summary>
public class MmtReportRequestDto
{
    public Guid RecordId { get; set; }

    public string ReportNumber { get; set; } = string.Empty;
}

/// <summary>
/// 评级字典的键 —— 与 <see cref="MmtRecordDetailDto.Grades"/> 里的
/// Surface / Indicator 字符串同字面（值由 MmtTestAppService 产出, 这里只做常量, 免得引擎与图表各写一遍）。
/// </summary>
public static class MmtReportGradeKeys
{
    public const string Top = "top";
    public const string Bottom = "bottom";

    public const string WettingTime = "wettingTime";
    public const string AbsorptionRate = "absorptionRate";
    public const string MaxWettedRadius = "maxWettedRadius";
    public const string SpreadingSpeed = "spreadingSpeed";
    public const string OneWayTransport = "oneWayTransport";
    public const string OverallMoistureManagement = "overallMoistureManagement";
}

/// <summary>
/// MMT 报告填充模型（PHY_AATCC195 / PHY_GB21655.2 共用）——
/// Application 层定稿, Infrastructure 层只落格。
/// 数值均已 2 位小数; 空记录（legacy_tabulated）全 0, 评级按 0 落级。
/// </summary>
public sealed class MmtReportFillModel
{
    public string ReportNumber { get; init; } = string.Empty;

    /// <summary>页眉 Dated（yyyy-MM-dd）</summary>
    public string TestDateText { get; init; } = string.Empty;

    /// <summary>测试数量</summary>
    public int SpecimenCount { get; init; }

    /// <summary>布料</summary>
    public string? Material { get; init; }

    /// <summary>测点</summary>
    public string? SampleNo { get; init; }

    /// <summary>样品半径(mm)</summary>
    public decimal? SpecimenRadiusMm { get; init; }

    /// <summary>页脚 °C 格; null → 该格保留模板横线不写</summary>
    public string? TemperatureText { get; init; }

    /// <summary>页脚 %RH 格; null → 该格保留模板横线不写</summary>
    public string? HumidityText { get; init; }

    public double WtTop { get; init; }

    public double WtBottom { get; init; }

    public double ArTop { get; init; }

    public double ArBottom { get; init; }

    public double MwrTop { get; init; }

    public double MwrBottom { get; init; }

    public double SsTop { get; init; }

    public double SsBottom { get; init; }

    public double Aopi { get; init; }

    public double Ommc { get; init; }

    /// <summary>
    /// 12 行评级的查表版（键 = (surface, indicator), 见 <see cref="MmtReportGradeKeys"/>）。
    /// 单向传递指数 / 综合传递指数两个表面同值（评级服务对同一个数出两行）。
    /// </summary>
    public IReadOnlyDictionary<(string Surface, string Indicator), int> Grades { get; init; }
        = new Dictionary<(string Surface, string Indicator), int>();

    /// <summary>评级柱状图 PNG（性能指标分级）; null → 不插图</summary>
    public byte[]? ChartPng { get; init; }
}
