using System;

namespace NX_lims_Softlines_Command_System.src.Infrastructure.Data.Persistence;

/// <summary>MMT 测试记录头（对应 dbo.mmt_test，一次测试一行）。</summary>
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

    /// <summary>computed / legacy_tabulated</summary>
    public string MetricsSource { get; set; } = null!;

    /// <summary>new / legacy</summary>
    public string SourceSystem { get; set; } = null!;

    public int? LegacySid { get; set; }

    public DateTime CreatedAt { get; set; }

    public string? CreatedBy { get; set; }
}
