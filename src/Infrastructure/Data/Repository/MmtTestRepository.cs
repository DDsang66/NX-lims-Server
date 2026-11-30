// ============================================================
// MMT 测试记录仓储 (MmtTestRepository)
//
// 职责: 领域聚合根 (Domain.MmtTest) ↔ 持久化实体 (Persistence.MmtTest /
//       Persistence.MmtSpecimen) 的转换, 不包含业务规则。
//
// 关键约定（照 PhysicalWeightRecordRepository）:
//   - 写入只做 Add/Update 登记, 不调用 SaveChanges —— 由 IUnitOfWork 统一提交;
//   - 读取一律 AsNoTracking;
//   - 入库用 Mapster 的 Adapt（MmtMappingConfig）, 出库用私有 Map(Reconstitute)。
//
// 一处例外（有意为之, 文件内对应方法有注释）:
//   - DeleteAsync 用 ExecuteDeleteAsync, 是立即执行的 SQL,
//     调用方必须包在事务里; 曲线点数太大, 不能用 RemoveRange 装进跟踪器。
//   - 曲线点完全不经 EF 跟踪, 由 IMmtCurveBulkWriter 走 SqlBulkCopy。
// ============================================================
using Mapster;
using Microsoft.EntityFrameworkCore;
using NX_lims_Softlines_Command_System.src.Domain.Aggregeates.MmtContext;
using NX_lims_Softlines_Command_System.src.Domain.Aggregeates.MmtContext.ValueObj;
using NX_lims_Softlines_Command_System.src.Domain.Contract.Repository.MmtContext;
using NX_lims_Softlines_Command_System.src.Domain.Share.DependencyInject;
using NX_lims_Softlines_Command_System.src.Infrastructure.Data.Persistence;
using MmtTest = NX_lims_Softlines_Command_System.src.Domain.Aggregeates.MmtContext.MmtTest;
using MmtSpecimen = NX_lims_Softlines_Command_System.src.Domain.Aggregeates.MmtContext.MmtSpecimen;
using SpecimenPo = NX_lims_Softlines_Command_System.src.Infrastructure.Data.Persistence.MmtSpecimen;


namespace NX_lims_Softlines_Command_System.src.Infrastructure.Data.Repository;

/// <summary>MMT 测试记录仓储实现 — Domain↔持久化实体映射, 不自调 SaveChanges(由 IUnitOfWork 统一提交)。</summary>
public class MmtTestRepository : IMmtTestRepository, IScopedDependency
{
    private readonly dbContext _context;

    public MmtTestRepository(dbContext context) { _context = context; }

    public async Task<MmtTest?> GetByIdAsync(MmtTestId id, CancellationToken ct)
    {
        var po = await _context.MmtTests.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == id.Value, ct);
        if (po == null) return null;

        var specimens = await _context.MmtSpecimens.AsNoTracking()
            .Where(s => s.TestId == po.Id)
            .OrderBy(s => s.SpecimenNo)
            .ToListAsync(ct);

        return Map(po, specimens);
    }

    public async Task<(IReadOnlyList<MmtTest> Items, int Total)> GetPagedAsync(
        string? keyword, int pageNum, int pageSize, CancellationToken ct)
    {
        if (pageNum < 1) pageNum = 1;
        if (pageSize < 1) pageSize = 20;

        var query = _context.MmtTests.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(keyword))
        {
            var k = keyword.Trim();
            query = query.Where(t =>
                t.RecordName.Contains(k)
                || (t.Material != null && t.Material.Contains(k))
                || (t.SampleNo != null && t.SampleNo.Contains(k)));
        }

        var total = await query.CountAsync(ct);

        // 列表只要记录头：试样不查, 用空集合重建（统计行与评级都在详情里现算）
        var pos = await query
            .OrderByDescending(t => t.TestDate)
            .ThenByDescending(t => t.CreatedAt)
            .Skip((pageNum - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        return (pos.Select(po => Map(po, Array.Empty<Persistence.MmtSpecimen>())).ToList(), total);
    }

    public async Task AddAsync(MmtTest test, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(test);

        await _context.MmtTests.AddAsync(test.Adapt<Persistence.MmtTest>(), ct);

        // 子实体的外键由父聚合给出 —— Mapster 看不到父节点, 这里补 test_id
        foreach (var specimen in test.Specimens)
        {
            var po = specimen.Adapt<Persistence.MmtSpecimen>();
            po.TestId = test.Id.Value;
            await _context.MmtSpecimens.AddAsync(po, ct);
        }
    }

    /// <summary>
    /// 硬删除（立即执行 SQL）。顺序固定：曲线 → 试样 → 记录头（FK 是 NoAction，不依赖级联）。
    /// 调用方负责事务：这里只删, 不提交。
    /// </summary>
    public async Task<bool> DeleteAsync(MmtTestId id, CancellationToken ct)
    {
        var testId = id.Value;

        await _context.MmtCurvePoints.Where(p => p.TestId == testId).ExecuteDeleteAsync(ct);
        await _context.MmtSpecimens.Where(s => s.TestId == testId).ExecuteDeleteAsync(ct);

        return await _context.MmtTests.Where(t => t.Id == testId).ExecuteDeleteAsync(ct) > 0;
    }

    public Task<bool> ExistsLegacyAsync(int legacySid, CancellationToken ct)
        => _context.MmtTests.AsNoTracking().AnyAsync(
            t => t.SourceSystem == MmtSourceSystem.Legacy && t.LegacySid == legacySid, ct);

    public async Task<MmtTest?> GetByLegacySidAsync(int legacySid, CancellationToken ct)
    {
        var po = await _context.MmtTests.AsNoTracking()
            .FirstOrDefaultAsync(t => t.SourceSystem == MmtSourceSystem.Legacy && t.LegacySid == legacySid, ct);
        if (po == null) return null;

        var specimens = await _context.MmtSpecimens.AsNoTracking()
            .Where(s => s.TestId == po.Id)
            .OrderBy(s => s.SpecimenNo)
            .ToListAsync(ct);

        return Map(po, specimens);
    }

    /// <summary>持久化实体 → 领域聚合根。用 Reconstitute 原样还原历史值（Create 会重置 CreatedAt）。</summary>
    private static MmtTest Map(Persistence.MmtTest po, IReadOnlyList<Persistence.MmtSpecimen> specimens)
        => MmtTest.Reconstitute(
            new MmtTestId(po.Id),
            po.RecordName,
            po.TestDate,
            po.StandardNo,
            po.Material,
            po.SampleNo,
            po.SampleName,
            po.SpecimenRadiusMm,
            po.EquipmentModel,
            po.Temperature,
            po.Humidity,
            po.Operator,
            po.SpecimenCount,
            po.TopCoefficient,
            po.BottomCoefficient,
            po.MetricsSource,
            po.SourceSystem,
            po.LegacySid,
            po.CreatedAt,
            po.CreatedBy,
            specimens.Select(MapSpecimen).ToList());

    private static MmtSpecimen MapSpecimen(SpecimenPo po)
        => MmtSpecimen.Create(
            po.SpecimenNo,
            new MmtSpecimenMetrics(
                po.WtTop, po.WtBottom, po.ArTop, po.ArBottom,
                po.MwrTop, po.MwrBottom, po.SsTop, po.SsBottom, po.Aopi, po.Ommc),
            po.CreatedAt,
            po.Id);
}
