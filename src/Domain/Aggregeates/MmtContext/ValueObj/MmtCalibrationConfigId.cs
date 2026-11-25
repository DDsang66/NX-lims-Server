using NX_lims_Softlines_Command_System.src.Domain.Share;

namespace NX_lims_Softlines_Command_System.src.Domain.Aggregeates.MmtContext.ValueObj;

public sealed class MmtCalibrationConfigId : AggregateRootId<Guid>
{
    public MmtCalibrationConfigId(Guid value)
        : base(value)
    {
        if (value == Guid.Empty)
            throw new ArgumentException("MmtCalibrationConfigId cannot be empty", nameof(value));
    }

    public static MmtCalibrationConfigId New() => new(Guid.NewGuid());
}
