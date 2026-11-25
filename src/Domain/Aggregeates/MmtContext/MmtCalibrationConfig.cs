using NX_lims_Softlines_Command_System.src.Domain.Aggregeates.MmtContext.ValueObj;
using NX_lims_Softlines_Command_System.src.Domain.Share;

namespace NX_lims_Softlines_Command_System.src.Domain.Aggregeates.MmtContext;

/// <summary>
/// MMT 修正系数配置（单行）。改这里只影响之后的新测试；
/// 历史记录用各自的系数快照（MmtTest.TopCoefficient / BottomCoefficient）。
/// </summary>
public sealed class MmtCalibrationConfig : AggregateRoot<MmtCalibrationConfigId, Guid>
{
    /// <summary>浸水面（上）修正系数，原软件默认 0.65</summary>
    public double TopCoefficient { get; private set; }

    /// <summary>渗水面（下）修正系数，原软件默认 0.75</summary>
    public double BottomCoefficient { get; private set; }

    public DateTime UpdatedAt { get; private set; }

    public string? UpdatedBy { get; private set; }

    private MmtCalibrationConfig() { }

    public static MmtCalibrationConfig Create(
        MmtCalibrationConfigId id, double topCoefficient, double bottomCoefficient, string? updatedBy)
        => new()
        {
            Id = id,
            TopCoefficient = EnsurePositive(topCoefficient),
            BottomCoefficient = EnsurePositive(bottomCoefficient),
            UpdatedAt = DateTime.UtcNow,
            UpdatedBy = updatedBy
        };

    public static MmtCalibrationConfig Reconstitute(
        MmtCalibrationConfigId id, double topCoefficient, double bottomCoefficient,
        DateTime updatedAt, string? updatedBy)
        => new()
        {
            Id = id,
            TopCoefficient = topCoefficient,
            BottomCoefficient = bottomCoefficient,
            UpdatedAt = updatedAt,
            UpdatedBy = updatedBy
        };

    public void Update(double topCoefficient, double bottomCoefficient, string? updatedBy)
    {
        TopCoefficient = EnsurePositive(topCoefficient);
        BottomCoefficient = EnsurePositive(bottomCoefficient);
        UpdatedAt = DateTime.UtcNow;
        UpdatedBy = updatedBy;
    }

    private static double EnsurePositive(double value)
        => value > 0 ? value : throw new ArgumentOutOfRangeException(nameof(value), "修正系数必须大于 0");
}
