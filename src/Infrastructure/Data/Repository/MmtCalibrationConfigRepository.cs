// ============================================================
// MMT 修正系数仓储 (MmtCalibrationConfigRepository)
//
// 单行配置表, 照 Aatcc201ConfigRepository 的做法:
//   - 读 AsNoTracking, 取唯一一行;
//   - Upsert 查得到就 Adapt 覆盖已跟踪实体, 查不到就 Add;
//   - 不调 SaveChanges, 由 IUnitOfWork 统一提交。
//
// 注意: 改这里只影响之后的新测试; 历史记录用 mmt_test 上的系数快照。
// ============================================================
using Mapster;
using Microsoft.EntityFrameworkCore;
using NX_lims_Softlines_Command_System.src.Domain.Aggregeates.MmtContext;
using NX_lims_Softlines_Command_System.src.Domain.Aggregeates.MmtContext.ValueObj;
using NX_lims_Softlines_Command_System.src.Domain.Contract.Repository.MmtContext;
using NX_lims_Softlines_Command_System.src.Domain.Share.DependencyInject;
// 不写 using ...Infrastructure.Data.Persistence —— 领域聚合根与持久化实体同名
// MmtCalibrationConfig, 持久化实体一律用父命名空间限定名 Persistence.MmtCalibrationConfig。

namespace NX_lims_Softlines_Command_System.src.Infrastructure.Data.Repository;

/// <summary>MMT 修正系数仓储实现。</summary>
public class MmtCalibrationConfigRepository : IMmtCalibrationConfigRepository, IScopedDependency
{
    private readonly Persistence.dbContext _context;

    public MmtCalibrationConfigRepository(Persistence.dbContext context) { _context = context; }

    public async Task<MmtCalibrationConfig?> GetAsync(CancellationToken ct)
    {
        var po = await _context.MmtCalibrationConfigs.AsNoTracking()
            .OrderBy(x => x.Id)
            .FirstOrDefaultAsync(ct);
        return po == null ? null : Map(po);
    }

    public async Task UpsertAsync(MmtCalibrationConfig config, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(config);

        var po = await _context.MmtCalibrationConfigs.FirstOrDefaultAsync(ct);
        if (po == null)
        {
            await _context.MmtCalibrationConfigs.AddAsync(config.Adapt<Persistence.MmtCalibrationConfig>(), ct);
        }
        else
        {
            config.Adapt(po);
        }
    }

    /// <summary>持久化实体 → 领域聚合根（用 Reconstitute 原样还原 UpdatedAt/UpdatedBy）。</summary>
    private static MmtCalibrationConfig Map(Persistence.MmtCalibrationConfig po)
        => MmtCalibrationConfig.Reconstitute(
            new MmtCalibrationConfigId(po.Id),
            po.TopCoefficient,
            po.BottomCoefficient,
            po.UpdatedAt,
            po.UpdatedBy);
}
