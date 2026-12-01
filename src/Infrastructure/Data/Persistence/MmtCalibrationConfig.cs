using System;
using System.Collections.Generic;

namespace NX_lims_Softlines_Command_System.src.Infrastructure.Data.Persistence;

public partial class MmtCalibrationConfig
{
    public Guid Id { get; set; }

    public double TopCoefficient { get; set; }

    public double BottomCoefficient { get; set; }

    public DateTime UpdatedAt { get; set; }

    public string? UpdatedBy { get; set; }
}
