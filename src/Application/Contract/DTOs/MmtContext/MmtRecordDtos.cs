namespace NX_lims_Softlines_Command_System.src.Application.Contract.DTOs.MmtContext;

// ============================================================
// MMT 记录相关 DTO（保存 / 列表 / 详情 / 曲线 / 修正系数 / 校准指令）
//
// 约定:
//   - 指标一律用 MmtMetricsDto（10 项, 2 位小数）, 与计算结果同构;
//   - 统计行不落库, 详情里现算后随记录一起返回;
//   - 表面/指标等级用字符串（"top"/"bottom"、"wettingTime"…）, 由前端映射中文标签。
// ============================================================

/// <summary>保存一次测试：记录头 + 逐试样原始曲线（指标由后端算, 不信客户端）。</summary>
public class MmtSaveRecordRequestDto
{
    /// <summary>记录名（历史数据沿用原名, 如 样501043）</summary>
    public string RecordName { get; set; } = string.Empty;

    /// <summary>测试日期；不传按当天</summary>
    public DateTime? TestDate { get; set; }

    public string? StandardNo { get; set; }

    public string? Material { get; set; }

    public string? SampleNo { get; set; }

    public string? SampleName { get; set; }

    /// <summary>试样半径(mm), 原软件界面输入</summary>
    public decimal? SpecimenRadiusMm { get; set; }

    public string? EquipmentModel { get; set; }

    public double? Temperature { get; set; }

    public double? Humidity { get; set; }

    public string? Operator { get; set; }

    /// <summary>每组试样数（原 Ttimes，仅记录头保留；统计行按全部试样算）；不传按试样总数</summary>
    public int SpecimenCount { get; set; }

    /// <summary>浸水面系数快照；为空取当前配置</summary>
    public double? TopCoefficient { get; set; }

    /// <summary>渗水面系数快照；为空取当前配置</summary>
    public double? BottomCoefficient { get; set; }

    public string? CreatedBy { get; set; }

    /// <summary>试样与原始曲线（顺序按 SpecimenNo 排序后入库）</summary>
    public List<MmtCurveInputSpecimenDto> Specimens { get; set; } = new();
}

/// <summary>分页列表的一行（只含记录头, 不含试样与曲线）。</summary>
public class MmtRecordListItemDto
{
    public Guid Id { get; set; }

    public string RecordName { get; set; } = string.Empty;

    public DateTime TestDate { get; set; }

    public string? StandardNo { get; set; }

    public string? Material { get; set; }

    public string? SampleNo { get; set; }

    public string? SampleName { get; set; }

    public int SpecimenCount { get; set; }

    public double TopCoefficient { get; set; }

    public double BottomCoefficient { get; set; }

    /// <summary>computed / legacy_tabulated</summary>
    public string MetricsSource { get; set; } = string.Empty;

    /// <summary>new / legacy</summary>
    public string SourceSystem { get; set; } = string.Empty;

    public int? LegacySid { get; set; }

    public DateTime CreatedAt { get; set; }
}

/// <summary>记录详情：头 + 试样 + 现算统计行 + 评级。</summary>
public class MmtRecordDetailDto
{
    public Guid Id { get; set; }

    public string RecordName { get; set; } = string.Empty;

    public DateTime TestDate { get; set; }

    public string? StandardNo { get; set; }

    public string? Material { get; set; }

    public string? SampleNo { get; set; }

    public string? SampleName { get; set; }

    public decimal? SpecimenRadiusMm { get; set; }

    public string? EquipmentModel { get; set; }

    public double? Temperature { get; set; }

    public double? Humidity { get; set; }

    public string? Operator { get; set; }

    public int SpecimenCount { get; set; }

    public double TopCoefficient { get; set; }

    public double BottomCoefficient { get; set; }

    public string MetricsSource { get; set; } = string.Empty;

    public string SourceSystem { get; set; } = string.Empty;

    public int? LegacySid { get; set; }

    public DateTime CreatedAt { get; set; }

    public string? CreatedBy { get; set; }

    /// <summary>试样指标, 按 SpecimenNo 升序</summary>
    public List<MmtSpecimenResultDto> Specimens { get; set; } = new();

    /// <summary>统计行（最大值/最小值/平均值/CV）, 按该记录全部试样现算</summary>
    public List<MmtStatisticsDto> Statistics { get; set; } = new();

    /// <summary>自动评级 12 行（全试样平均值为输入）</summary>
    public List<MmtGradeRowDto> Grades { get; set; } = new();
}

/// <summary>单个试样的入库指标。</summary>
public class MmtSpecimenResultDto
{
    public int SpecimenNo { get; set; }

    public MmtMetricsDto Metrics { get; set; } = new();
}

/// <summary>全部试样的统计四行（各自 10 项）。</summary>
public class MmtStatisticsDto
{
    public int SampleCount { get; set; }

    public MmtMetricsDto Max { get; set; } = new();

    public MmtMetricsDto Min { get; set; } = new();

    public MmtMetricsDto Average { get; set; } = new();

    public MmtMetricsDto Cv { get; set; } = new();
}

/// <summary>评级表一行。</summary>
public class MmtGradeRowDto
{
    /// <summary>top（浸水面）/ bottom（渗水面）</summary>
    public string Surface { get; set; } = string.Empty;

    /// <summary>wettingTime / absorptionRate / maxWettedRadius / spreadingSpeed / oneWayTransport / overallMoistureManagement</summary>
    public string Indicator { get; set; } = string.Empty;

    /// <summary>1–5 级</summary>
    public int Grade { get; set; }
}

/// <summary>一条曲线（一个试样一个表面）, 列式返回。</summary>
public class MmtCurveDto
{
    public int SpecimenNo { get; set; }

    /// <summary>top（浸水面）/ bottom（渗水面）</summary>
    public string Surface { get; set; } = string.Empty;

    public double[] TimeSec { get; set; } = Array.Empty<double>();

    public double[] R1 { get; set; } = Array.Empty<double>();

    public double[] R2 { get; set; } = Array.Empty<double>();

    public double[] R3 { get; set; } = Array.Empty<double>();

    public double[] R4 { get; set; } = Array.Empty<double>();

    public double[] R5 { get; set; } = Array.Empty<double>();

    public double[] R6 { get; set; } = Array.Empty<double>();

    /// <summary>逐点半径档位（0–6）</summary>
    public double[] Radius { get; set; } = Array.Empty<double>();
}

/// <summary>修正系数配置（单行）。</summary>
public class MmtConfigDto
{
    public double TopCoefficient { get; set; }

    public double BottomCoefficient { get; set; }

    public DateTime UpdatedAt { get; set; }

    public string? UpdatedBy { get; set; }
}

/// <summary>保存修正系数。</summary>
public class MmtConfigSaveDto
{
    public double TopCoefficient { get; set; }

    public double BottomCoefficient { get; set; }

    public string? UpdatedBy { get; set; }
}

/// <summary>
/// 校准指令请求。mode:
/// speed（转速校正, 需 Speed）/ zero（零位）/ channel（通道）/ coefficient（修正系数）。
/// 本接口只生成下发给仪器的 14 字节帧, 不落库；coefficient 的值要保存请再调 PUT config。
/// </summary>
public class MmtCalibrateRequestDto
{
    public string Mode { get; set; } = string.Empty;

    /// <summary>转速校正的目标值（0–65535）</summary>
    public int? Speed { get; set; }

    /// <summary>修正系数下发值（0 &lt; v ≤ 2.55, 帧里 ×100）</summary>
    public double? TopCoefficient { get; set; }

    public double? BottomCoefficient { get; set; }
}

/// <summary>生成好的串口指令帧（14 字节, 末尾补 0）。</summary>
public class MmtCalibrateResultDto
{
    public string Mode { get; set; } = string.Empty;

    /// <summary>十六进制串（大写, 无分隔）, 前端可转 Uint8Array 后直接写串口</summary>
    public string Hex { get; set; } = string.Empty;

    /// <summary>逐字节十进制值（0–255）, 方便前端直接构造字节数组</summary>
    public int[] Bytes { get; set; } = Array.Empty<int>();
}
