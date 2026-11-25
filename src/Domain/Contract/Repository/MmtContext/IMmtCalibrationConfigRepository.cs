using NX_lims_Softlines_Command_System.src.Domain.Aggregeates.MmtContext;
using NX_lims_Softlines_Command_System.src.Domain.Share.DependencyInject;

namespace NX_lims_Softlines_Command_System.src.Domain.Contract.Repository.MmtContext;

/// <summary>MMT 修正系数仓储（单行配置，照 Aatcc201ConfigRepository 的做法）。</summary>
public interface IMmtCalibrationConfigRepository : IScopedDependency
{
    /// <summary>读唯一一行；库里没种子行时返回 null。</summary>
    Task<MmtCalibrationConfig?> GetAsync(CancellationToken ct);

    /// <summary>有则覆盖、无则新增。只登记，不提交。</summary>
    Task UpsertAsync(MmtCalibrationConfig config, CancellationToken ct);
}
