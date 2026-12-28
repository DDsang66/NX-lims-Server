using Microsoft.EntityFrameworkCore;
using OdmNx.Host.Application.Interfaces;
using OdmNx.Host.Domain.Aggregates.ParameterScopes;
using OdmNx.Host.Domain.ValueObjects;
using OdmNx.Host.Infrastructure.Persistence;

namespace OdmNx.Host.Infrastructure.Repositories;

/// <summary>标准聚合 EF 仓储实现。</summary>
public sealed class StandardRepository : EfRepositoryBase<Standard, StandardId>, IStandardRepository
{
    /// <summary>注入宿主 DbContext。</summary>
    public StandardRepository(HostDbContext dbContext) : base(dbContext)
    {
    }

    /// <inheritdoc />
    public override async ValueTask<Standard?> GetByIdAsync(StandardId id, CancellationToken cancellationToken = default)
    {
        if (id is null)
            throw new ArgumentNullException(nameof(id));
        return await DbSet.FirstOrDefaultAsync(item => item.Id == id, cancellationToken);
    }

    /// <inheritdoc />
    public Task<bool> ExistsAsync(StandardId id, CancellationToken cancellationToken = default)
    {
        if (id is null)
            throw new ArgumentNullException(nameof(id));
        return DbSet.AnyAsync(item => item.Id == id, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<Standard>> ListAsync(CancellationToken cancellationToken = default)
    {
        var items = await DbSet.AsNoTracking().ToListAsync(cancellationToken);
        return items
            .OrderBy(item => item.Id.Value, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }
}

/// <summary>标准族聚合 EF 仓储实现。</summary>
public sealed class StandardFamilyRepository
    : EfRepositoryBase<StandardFamily, StandardFamilyId>, IStandardFamilyRepository
{
    /// <summary>注入宿主 DbContext。</summary>
    public StandardFamilyRepository(HostDbContext dbContext) : base(dbContext)
    {
    }

    /// <inheritdoc />
    public override async ValueTask<StandardFamily?> GetByIdAsync(
        StandardFamilyId id,
        CancellationToken cancellationToken = default)
    {
        if (id is null)
            throw new ArgumentNullException(nameof(id));
        return await DbSet.FirstOrDefaultAsync(item => item.Id == id, cancellationToken);
    }

    /// <inheritdoc />
    public Task<bool> ExistsAsync(StandardFamilyId id, CancellationToken cancellationToken = default)
    {
        if (id is null)
            throw new ArgumentNullException(nameof(id));
        return DbSet.AnyAsync(item => item.Id == id, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<StandardFamily>> ListAsync(CancellationToken cancellationToken = default)
    {
        var items = await DbSet.AsNoTracking().ToListAsync(cancellationToken);
        return items
            .OrderBy(item => item.Id.Value, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }
}

/// <summary>设备/程序配置聚合 EF 仓储实现。</summary>
public sealed class ProcedureProfileRepository
    : EfRepositoryBase<ProcedureProfile, ProcedureProfileId>, IProcedureProfileRepository
{
    /// <summary>注入宿主 DbContext。</summary>
    public ProcedureProfileRepository(HostDbContext dbContext) : base(dbContext)
    {
    }

    /// <inheritdoc />
    public override async ValueTask<ProcedureProfile?> GetByIdAsync(
        ProcedureProfileId id,
        CancellationToken cancellationToken = default)
    {
        if (id is null)
            throw new ArgumentNullException(nameof(id));
        return await DbSet.FirstOrDefaultAsync(item => item.Id == id, cancellationToken);
    }

    /// <inheritdoc />
    public Task<bool> ExistsAsync(ProcedureProfileId id, CancellationToken cancellationToken = default)
    {
        if (id is null)
            throw new ArgumentNullException(nameof(id));
        return DbSet.AnyAsync(item => item.Id == id, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ProcedureProfile>> ListAsync(CancellationToken cancellationToken = default)
    {
        var items = await DbSet.AsNoTracking().ToListAsync(cancellationToken);
        return items
            .OrderBy(item => item.Id.Value, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }
}
