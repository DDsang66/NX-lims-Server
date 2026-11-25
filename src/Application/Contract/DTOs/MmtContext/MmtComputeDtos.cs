namespace NX_lims_Softlines_Command_System.src.Application.Contract.DTOs.MmtContext;

// ============================================================
// MMT 在线计算（POST api/Mmt/compute）—— 原始曲线进、10 项指标出, 不落库。
//
// 点位只需要 TimeSec + R1..R6：逐点半径档位由后端按原软件解析帧的规则
// （最高的非零环, 0–6）自己算, 前端不必传, 也避免客户端算错。
// 系数不传则取库里当前配置；传了就用传的（用于"改值先看效果"）。
// ============================================================

/// <summary>MMT 计算请求：逐试样的上下表面原始曲线。</summary>
public class MmtComputeRequestDto
{
    /// <summary>浸水面修正系数；为空取当前配置</summary>
    public double? TopCoefficient { get; set; }

    /// <summary>渗水面修正系数；为空取当前配置</summary>
    public double? BottomCoefficient { get; set; }

    /// <summary>试样列表（顺序即入库后的试样顺序, 建议按 SpecimenNo 递增传）</summary>
    public List<MmtCurveInputSpecimenDto> Specimens { get; set; } = new();
}

/// <summary>单个试样的原始曲线：上、下表面各一组采样点。</summary>
public class MmtCurveInputSpecimenDto
{
    /// <summary>试样号（原结果表序号, 从 1 开始）</summary>
    public int SpecimenNo { get; set; }

    /// <summary>浸水面（原 TB=0）采样点</summary>
    public List<MmtCurveInputPointDto> Top { get; set; } = new();

    /// <summary>渗水面（原 TB=1）采样点</summary>
    public List<MmtCurveInputPointDto> Bottom { get; set; } = new();
}

/// <summary>一个采样点：时刻 + 6 路环的含水量（原帧 [1..12] ×0.1）。</summary>
public class MmtCurveInputPointDto
{
    /// <summary>时刻(s)</summary>
    public double TimeSec { get; set; }

    public double R1 { get; set; }

    public double R2 { get; set; }

    public double R3 { get; set; }

    public double R4 { get; set; }

    public double R5 { get; set; }

    public double R6 { get; set; }
}

/// <summary>MMT 计算结果：实际使用的系数 + 逐试样指标。</summary>
public class MmtComputeResultDto
{
    /// <summary>本次计算实际使用的浸水面系数（请求没传就是库里的当前值）</summary>
    public double TopCoefficient { get; set; }

    /// <summary>本次计算实际使用的渗水面系数</summary>
    public double BottomCoefficient { get; set; }

    public List<MmtComputedSpecimenDto> Specimens { get; set; } = new();
}

/// <summary>单个试样算出的 10 项指标。</summary>
public class MmtComputedSpecimenDto
{
    public int SpecimenNo { get; set; }

    public MmtMetricsDto Metrics { get; set; } = new();
}

/// <summary>10 项指标（顺序与原软件结果表一致, 均已四舍五入到 2 位）。</summary>
public class MmtMetricsDto
{
    /// <summary>浸水面浸湿时间(s)</summary>
    public double WtTop { get; set; }

    /// <summary>渗水面浸湿时间(s)</summary>
    public double WtBottom { get; set; }

    /// <summary>浸水面吸水速率(%/s)</summary>
    public double ArTop { get; set; }

    /// <summary>渗水面吸水速率(%/s)</summary>
    public double ArBottom { get; set; }

    /// <summary>浸水面浸湿半径(mm)</summary>
    public double MwrTop { get; set; }

    /// <summary>渗水面浸湿半径(mm)</summary>
    public double MwrBottom { get; set; }

    /// <summary>浸水面扩散速率(mm/s)</summary>
    public double SsTop { get; set; }

    /// <summary>渗水面扩散速率(mm/s)</summary>
    public double SsBottom { get; set; }

    /// <summary>单向传递指数</summary>
    public double Aopi { get; set; }

    /// <summary>动态传递综合指数</summary>
    public double Ommc { get; set; }
}
