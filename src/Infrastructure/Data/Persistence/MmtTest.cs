using System;
using System.Collections.Generic;

namespace NX_lims_Softlines_Command_System.src.Infrastructure.Data.Persistence;

public partial class MmtTest
{
    public Guid Id { get; set; }

    public string RecordName { get; set; } = null!;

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

    public string MetricsSource { get; set; } = null!;

    public string SourceSystem { get; set; } = null!;

    public int? LegacySid { get; set; }

    public DateTime CreatedAt { get; set; }

    public string? CreatedBy { get; set; }

    public virtual ICollection<MmtCurvePoint> MmtCurvePoints { get; set; } = new List<MmtCurvePoint>();

    public virtual ICollection<MmtSpecimen> MmtSpecimens { get; set; } = new List<MmtSpecimen>();
}
