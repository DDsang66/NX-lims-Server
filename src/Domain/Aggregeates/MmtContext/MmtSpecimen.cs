using NX_lims_Softlines_Command_System.src.Domain.Aggregeates.MmtContext.ValueObj;
using NX_lims_Softlines_Command_System.src.Domain.Share;

namespace NX_lims_Softlines_Command_System.src.Domain.Aggregeates.MmtContext;

/// <summary>一次 MMT 测试里的一个试样（聚合根 MmtTest 的子实体）。</summary>
public sealed class MmtSpecimen : Entity
{
    /// <summary>试样号（原结果表序号，从 1 开始）</summary>
    public int SpecimenNo { get; private set; }

    public MmtSpecimenMetrics Metrics { get; private set; } = MmtSpecimenMetrics.Zero;

    public DateTime CreatedAt { get; private set; }

    private MmtSpecimen() { }

    public static MmtSpecimen Create(
        int specimenNo,
        MmtSpecimenMetrics metrics,
        DateTime createdAt,
        Guid? id = null)
    {
        var specimen = new MmtSpecimen
        {
            SpecimenNo = specimenNo,
            Metrics = metrics ?? throw new ArgumentNullException(nameof(metrics)),
            CreatedAt = createdAt
        };

        if (id.HasValue)
            specimen.ReconstructId(id.Value);

        return specimen;
    }
}
