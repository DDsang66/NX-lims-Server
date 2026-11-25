using NX_lims_Softlines_Command_System.src.Domain.Aggregeates.MmtContext;
using NX_lims_Softlines_Command_System.src.Domain.Aggregeates.MmtContext.ValueObj;
using NX_lims_Softlines_Command_System.src.Domain.Share.DependencyInject;

namespace NX_lims_Softlines_Command_System.src.Domain.Contract.Repository.MmtContext;

/// <summary>
/// MMT 测试记录仓储（聚合根 = 记录头 + 试样明细；曲线点不进聚合，走 <see cref="IMmtCurveBulkWriter"/>）。
/// 写入只登记不提交，由 IUnitOfWork 统一 SaveChanges；删除是直接执行的 SQL（ExecuteDelete），
/// 必须由调用方包在事务里（应用服务 BeginTransaction → 删 → Commit）。
/// </summary>
public interface IMmtTestRepository : IScopedDependency
{
    /// <summary>按 Id 取记录头 + 全部试样（试样按 SpecimenNo 升序）；查不到返回 null。</summary>
    Task<MmtTest?> GetByIdAsync(MmtTestId id, CancellationToken ct);

    /// <summary>
    /// 分页列表（记录头，不含试样）。keyword 模糊匹配记录名 / 材料 / 样品号。
    /// 返回当前页与总条数，供 PagedResult 组装。
    /// </summary>
    Task<(IReadOnlyList<MmtTest> Items, int Total)> GetPagedAsync(
        string? keyword, int pageNum, int pageSize, CancellationToken ct);

    /// <summary>登记新增记录头 + 全部试样（不落库）。</summary>
    Task AddAsync(MmtTest test, CancellationToken ct);

    /// <summary>
    /// 硬删除：曲线点 → 试样 → 记录头，立刻执行。返回是否删到了记录头。
    /// 用 ExecuteDelete 而不是 RemoveRange —— 单条记录可达数万曲线点，不能装进跟踪器。
    /// </summary>
    Task<bool> DeleteAsync(MmtTestId id, CancellationToken ct);

    /// <summary>历史导入去重用：该 legacy_sid 是否已导入（source_system='legacy'）。</summary>
    Task<bool> ExistsLegacyAsync(int legacySid, CancellationToken ct);

    /// <summary>历史导入 --replace 用：按 legacy_sid 取已存在的记录（含试样）。</summary>
    Task<MmtTest?> GetByLegacySidAsync(int legacySid, CancellationToken ct);
}
