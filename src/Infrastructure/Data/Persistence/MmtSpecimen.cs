using System;

namespace NX_lims_Softlines_Command_System.src.Infrastructure.Data.Persistence;

/// <summary>MMT 单个试样的 10 项指标（对应 dbo.mmt_specimen）。</summary>
public partial class MmtSpecimen
{
    public Guid Id { get; set; }

    public Guid TestId { get; set; }

    public int SpecimenNo { get; set; }

    public double WtTop { get; set; }

    public double WtBottom { get; set; }

    public double ArTop { get; set; }

    public double ArBottom { get; set; }

    public double MwrTop { get; set; }

    public double MwrBottom { get; set; }

    public double SsTop { get; set; }

    public double SsBottom { get; set; }

    public double Aopi { get; set; }

    public double Ommc { get; set; }

    public DateTime CreatedAt { get; set; }

    /// <summary>所属测试（外键 TestId → dbo.mmt_test.id）。</summary>
    public virtual MmtTest MmtTest { get; set; } = null!;
}
