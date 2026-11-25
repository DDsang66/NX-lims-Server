using System;

namespace NX_lims_Softlines_Command_System.src.Infrastructure.Data.Persistence;

/// <summary>MMT 修正系数配置（对应 dbo.mmt_calibration_config，单行）。</summary>
public partial class MmtCalibrationConfig
{
    public Guid Id { get; set; }

    public double TopCoefficient { get; set; }

    public double BottomCoefficient { get; set; }

    public DateTime UpdatedAt { get; set; }

    public string? UpdatedBy { get; set; }
}
