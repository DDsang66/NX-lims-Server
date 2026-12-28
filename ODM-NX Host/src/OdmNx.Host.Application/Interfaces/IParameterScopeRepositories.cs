using OdmNx.Host.Domain.Aggregates.ParameterScopes;
using OdmNx.Host.Domain.ValueObjects;

namespace OdmNx.Host.Application.Interfaces;

/// <summary>标准聚合仓储端口。</summary>
public interface IStandardRepository : IRepository<Standard, StandardId>
{
    /// <summary>判断标准标识是否已存在。</summary>
    Task<bool> ExistsAsync(StandardId id, CancellationToken cancellationToken = default);

    /// <summary>读取全部标准（按标识排序）。</summary>
    Task<IReadOnlyList<Standard>> ListAsync(CancellationToken cancellationToken = default);
}

/// <summary>标准族聚合仓储端口。</summary>
public interface IStandardFamilyRepository : IRepository<StandardFamily, StandardFamilyId>
{
    /// <summary>判断标准族标识是否已存在。</summary>
    Task<bool> ExistsAsync(StandardFamilyId id, CancellationToken cancellationToken = default);

    /// <summary>读取全部标准族（按标识排序）。</summary>
    Task<IReadOnlyList<StandardFamily>> ListAsync(CancellationToken cancellationToken = default);
}

/// <summary>设备/程序配置聚合仓储端口。</summary>
public interface IProcedureProfileRepository : IRepository<ProcedureProfile, ProcedureProfileId>
{
    /// <summary>判断配置标识是否已存在。</summary>
    Task<bool> ExistsAsync(ProcedureProfileId id, CancellationToken cancellationToken = default);

    /// <summary>读取全部设备/程序配置（按标识排序）。</summary>
    Task<IReadOnlyList<ProcedureProfile>> ListAsync(CancellationToken cancellationToken = default);
}
