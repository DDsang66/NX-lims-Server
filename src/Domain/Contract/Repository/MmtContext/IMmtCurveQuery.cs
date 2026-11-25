using NX_lims_Softlines_Command_System.src.Domain.Aggregeates.MmtContext.Enums;
using NX_lims_Softlines_Command_System.src.Domain.Share.DependencyInject;

namespace NX_lims_Softlines_Command_System.src.Domain.Contract.Repository.MmtContext;

/// <summary>
/// 一个试样一个表面的曲线，按列存 —— 前端 v-chart 与报告画图都直接吃数组，
/// 不需要再逐点转对象。数组等长，下标即点序。
/// </summary>
public sealed record MmtCurveColumn(
    int SpecimenNo,
    MmtSurface Surface,
    double[] TimeSec,
    double[] R1,
    double[] R2,
    double[] R3,
    double[] R4,
    double[] R5,
    double[] R6,
    double[] Radius);

/// <summary>曲线查询（只读）。不分页 —— 分页会断掉时间连续性。</summary>
public interface IMmtCurveQuery : IScopedDependency
{
    /// <summary>
    /// 取某记录的曲线（可按试样号过滤）。maxPoints &gt; 0 且点数超过时按等间隔抽稀，
    /// 并保证包含最后一个点；默认全量返回。
    /// </summary>
    Task<IReadOnlyList<MmtCurveColumn>> GetByTestAsync(
        Guid testId, int? specimenNo, int? maxPoints, CancellationToken ct);
}
