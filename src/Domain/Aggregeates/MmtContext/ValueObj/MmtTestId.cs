using NX_lims_Softlines_Command_System.src.Domain.Share;

namespace NX_lims_Softlines_Command_System.src.Domain.Aggregeates.MmtContext.ValueObj;

public sealed class MmtTestId : AggregateRootId<Guid>
{
    public MmtTestId(Guid value)
        : base(value)
    {
        if (value == Guid.Empty)
            throw new ArgumentException("MmtTestId cannot be empty", nameof(value));
    }

    public static MmtTestId New() => new(Guid.NewGuid());
}
