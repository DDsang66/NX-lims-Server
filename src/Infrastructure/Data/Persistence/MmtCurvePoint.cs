using System;
using System.Collections.Generic;

namespace NX_lims_Softlines_Command_System.src.Infrastructure.Data.Persistence;

public partial class MmtCurvePoint
{
    public Guid TestId { get; set; }

    public int SpecimenNo { get; set; }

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

    public virtual MmtTest Test { get; set; } = null!;
}
