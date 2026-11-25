using NX_lims_Softlines_Command_System.src.Domain.Aggregeates.MmtContext.Enums;
using NX_lims_Softlines_Command_System.src.Domain.Aggregeates.MmtContext.ValueObj;
using NX_lims_Softlines_Command_System.src.Domain.Share.DependencyInject;

namespace NX_lims_Softlines_Command_System.src.Domain.Contract.Repository.MmtContext;

/// <summary>一条待写入的曲线：某试样、某表面、按时间顺序排列的采样点。</summary>
public sealed record MmtCurveSeries(
    int SpecimenNo,
    MmtSurface Surface,
    IReadOnlyList<MmtCurveSample> Samples);

/// <summary>
/// 曲线点批量写入（SqlBulkCopy）—— 单条记录最多几万点，逐行 Add 太慢。
/// 必须在调用方开启的 EF 事务内使用（与记录头/试样同一事务），否则记录头回滚后曲线会残留。
/// </summary>
public interface IMmtCurveBulkWriter : IScopedDependency
{
    /// <summary>写入该记录的全部曲线，返回写入点数。point_index 由 Samples 的下标决定（0 基）。</summary>
    Task<int> WriteAsync(Guid testId, IReadOnlyList<MmtCurveSeries> series, CancellationToken ct);
}
