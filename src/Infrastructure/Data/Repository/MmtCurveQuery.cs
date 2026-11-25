// ============================================================
// MMT 曲线查询 (MmtCurveQuery) —— 只读, 列式返回
//
// 一次测试的曲线量: 单试样单表面约 500–1,000 点, 5 个试样 × 2 面
// 也就一万行左右, 全量取回再按 (试样, 表面) 分组即可, 不做分页
// （分页会断掉时间连续性）。
// ============================================================
using Microsoft.EntityFrameworkCore;
using NX_lims_Softlines_Command_System.src.Domain.Aggregeates.MmtContext.Enums;
using NX_lims_Softlines_Command_System.src.Domain.Contract.Repository.MmtContext;
using NX_lims_Softlines_Command_System.src.Domain.Share.DependencyInject;
using NX_lims_Softlines_Command_System.src.Infrastructure.Data.Persistence;

namespace NX_lims_Softlines_Command_System.src.Infrastructure.Data.Repository;

/// <summary>曲线点查询实现（AsNoTracking + 按主键顺序）。</summary>
public class MmtCurveQuery : IMmtCurveQuery, IScopedDependency
{
    private readonly dbContext _context;

    public MmtCurveQuery(dbContext context) { _context = context; }

    public async Task<IReadOnlyList<MmtCurveColumn>> GetByTestAsync(
        Guid testId, int? specimenNo, int? maxPoints, CancellationToken ct)
    {
        var query = _context.MmtCurvePoints.AsNoTracking().Where(p => p.TestId == testId);

        if (specimenNo.HasValue)
            query = query.Where(p => p.SpecimenNo == specimenNo.Value);

        var rows = await query
            .OrderBy(p => p.SpecimenNo)
            .ThenBy(p => p.Surface)
            .ThenBy(p => p.PointIndex)
            .ToListAsync(ct);

        return rows
            .GroupBy(p => (p.SpecimenNo, p.Surface))
            .OrderBy(g => g.Key.SpecimenNo)
            .ThenBy(g => g.Key.Surface)
            .Select(g => BuildColumn(g.Key.SpecimenNo, g.Key.Surface, g.ToList(), maxPoints))
            .ToList();
    }

    private static MmtCurveColumn BuildColumn(
        int specimenNo, byte surface, IReadOnlyList<Persistence.MmtCurvePoint> rows, int? maxPoints)
    {
        var indices = SelectIndices(rows.Count, maxPoints);
        var count = indices.Length;

        var time = new double[count];
        var r1 = new double[count];
        var r2 = new double[count];
        var r3 = new double[count];
        var r4 = new double[count];
        var r5 = new double[count];
        var r6 = new double[count];
        var radius = new double[count];

        for (var i = 0; i < count; i++)
        {
            var row = rows[indices[i]];
            time[i] = row.TimeSec;
            r1[i] = row.R1;
            r2[i] = row.R2;
            r3[i] = row.R3;
            r4[i] = row.R4;
            r5[i] = row.R5;
            r6[i] = row.R6;
            radius[i] = row.Radius;
        }

        return new MmtCurveColumn(specimenNo, (MmtSurface)surface,
            time, r1, r2, r3, r4, r5, r6, radius);
    }

    /// <summary>
    /// 全量返回（maxPoints 为空或点数不超）或等间隔抽稀。
    /// 抽稀一定包含首尾两点 —— 曲线起止形状对判读很重要。
    /// </summary>
    private static int[] SelectIndices(int count, int? maxPoints)
    {
        if (count == 0)
            return Array.Empty<int>();

        if (!maxPoints.HasValue || maxPoints.Value <= 0 || count <= maxPoints.Value)
            return Enumerable.Range(0, count).ToArray();

        var limit = maxPoints.Value;
        if (limit == 1)
            return new[] { 0 };

        var step = (double)(count - 1) / (limit - 1);
        var indices = new int[limit];
        for (var i = 0; i < limit; i++)
            indices[i] = (int)Math.Round(i * step, MidpointRounding.AwayFromZero);

        indices[0] = 0;
        indices[limit - 1] = count - 1;
        return indices;
    }
}
