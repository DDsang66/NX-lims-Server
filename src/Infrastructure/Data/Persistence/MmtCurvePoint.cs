using System;

namespace NX_lims_Softlines_Command_System.src.Infrastructure.Data.Persistence;

/// <summary>
/// MMT 原始曲线点（对应 dbo.mmt_curve_point）。
/// 复合主键 (TestId, SpecimenNo, Surface, PointIndex)，无独立 Id / identity。
/// </summary>
public partial class MmtCurvePoint
{
    public Guid TestId { get; set; }

    public int SpecimenNo { get; set; }

    /// <summary>0 = 浸水面（上），1 = 渗水面（下）</summary>
    public byte Surface { get; set; }

    public int PointIndex { get; set; }

    public double TimeSec { get; set; }

    public double R1 { get; set; }

    public double R2 { get; set; }

    public double R3 { get; set; }

    public double R4 { get; set; }

    public double R5 { get; set; }

    public double R6 { get; set; }

    public double Radius { get; set; }
}
