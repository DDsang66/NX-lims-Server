using Microsoft.EntityFrameworkCore;
using OdmNx.Host.Application.Interfaces;
using OdmNx.Host.Domain.Aggregates.Bindings;
using OdmNx.Host.Domain.Aggregates.Policies;
using OdmNx.Host.Domain.Aggregates.Publications;
using OdmNx.Host.Domain.Enums;
using OdmNx.Host.Domain.ValueObjects;
using OdmNx.Host.Infrastructure.Persistence;

namespace OdmNx.Host.Infrastructure.Repositories;

/// <summary>规则集发布快照 EF 仓储实现。</summary>
public sealed class RuleSetPublicationRepository
    : EfRepositoryBase<RuleSetPublication, Guid>, IRuleSetPublicationRepository
{
    /// <summary>注入宿主 DbContext。</summary>
    public RuleSetPublicationRepository(HostDbContext dbContext) : base(dbContext)
    {
    }

    /// <inheritdoc />
    public Task<RuleSetPublication?> GetByReferenceAsync(string reference, CancellationToken cancellationToken = default)
    {
        var normalized = (reference?.Trim() ?? string.Empty).ToLower();
        return DbSet.FirstOrDefaultAsync(item => item.Reference.ToLower() == normalized, cancellationToken);
    }

    /// <inheritdoc />
    public Task<RuleSetPublication?> GetActiveAsync(
        RuleSetScopeType scopeType,
        string? scopeKey,
        CancellationToken cancellationToken = default)
    {
        var normalizedKey = scopeType == RuleSetScopeType.Global ? string.Empty : scopeKey?.Trim() ?? string.Empty;
        return DbSet.FirstOrDefaultAsync(
            item => item.ScopeType == scopeType &&
                    item.ScopeKey == normalizedKey &&
                    item.Status == RuleSetPublicationStatus.Active,
            cancellationToken);
    }

    /// <inheritdoc />
    public Task<bool> ExistsReferenceAsync(string reference, CancellationToken cancellationToken = default)
    {
        var normalized = (reference?.Trim() ?? string.Empty).ToLower();
        return DbSet.AnyAsync(item => item.Reference.ToLower() == normalized, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<RuleSetPublication>> ListAsync(
        RuleSetScopeType? scopeType = null,
        string? scopeKey = null,
        RuleSetPublicationStatus? status = null,
        CancellationToken cancellationToken = default)
    {
        var query = DbSet.AsNoTracking().AsQueryable();
        if (scopeType.HasValue)
            query = query.Where(item => item.ScopeType == scopeType.Value);
        if (!string.IsNullOrWhiteSpace(scopeKey))
        {
            var normalizedKey = scopeKey.Trim();
            query = query.Where(item => item.ScopeKey == normalizedKey);
        }
        if (status.HasValue)
            query = query.Where(item => item.Status == status.Value);

        var items = await query.ToListAsync(cancellationToken);
        return items
            .OrderBy(item => item.ScopeType)
            .ThenBy(item => item.ScopeKey, StringComparer.OrdinalIgnoreCase)
            .ThenBy(item => item.Version, StringComparer.Ordinal)
            .ToArray();
    }
}

/// <summary>测试项-标准绑定 EF 仓储实现。</summary>
public sealed class TestItemStandardBindingRepository
    : EfRepositoryBase<TestItemStandardBinding, Guid>, ITestItemStandardBindingRepository
{
    /// <summary>注入宿主 DbContext。</summary>
    public TestItemStandardBindingRepository(HostDbContext dbContext) : base(dbContext)
    {
    }

    /// <inheritdoc />
    public override async ValueTask<TestItemStandardBinding?> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default)
        => await DbSet.FirstOrDefaultAsync(item => item.Id == id, cancellationToken);

    /// <inheritdoc />
    public Task<bool> ExistsAsync(
        TestItemId testItemId,
        StandardId? standardId,
        StandardFamilyId? standardFamilyId,
        CancellationToken cancellationToken = default)
    {
        return DbSet.AnyAsync(
            item => item.TestItemId == testItemId &&
                    (standardId == null ? item.StandardId == null : item.StandardId == standardId) &&
                    (standardFamilyId == null ? item.StandardFamilyId == null : item.StandardFamilyId == standardFamilyId),
            cancellationToken);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<TestItemStandardBinding>> ListByTestItemAsync(
        TestItemId testItemId,
        CancellationToken cancellationToken = default)
    {
        return await DbSet
            .Where(item => item.TestItemId == testItemId)
            .OrderBy(item => item.Priority)
            .ThenBy(item => item.CreatedAtUtc)
            .ToListAsync(cancellationToken);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<TestItemStandardBinding>> ListAllAsync(
        CancellationToken cancellationToken = default)
    {
        var items = await DbSet.AsNoTracking().ToListAsync(cancellationToken);
        return items
            .OrderBy(item => item.CreatedAtUtc)
            .ThenBy(item => item.Id)
            .ToArray();
    }
}

/// <summary>需求策略 EF 仓储实现。</summary>
public sealed class RequirementPolicyRepository
    : EfRepositoryBase<RequirementPolicy, Guid>, IRequirementPolicyRepository
{
    /// <summary>注入宿主 DbContext。</summary>
    public RequirementPolicyRepository(HostDbContext dbContext) : base(dbContext)
    {
    }

    /// <inheritdoc />
    public override async ValueTask<RequirementPolicy?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
        => await DbSet.FirstOrDefaultAsync(item => item.Id == id, cancellationToken);

    /// <inheritdoc />
    public Task<bool> ExistsByKeyAsync(
        RuleSetScopeType scopeType,
        string? scopeKey,
        string policyKey,
        CancellationToken cancellationToken = default)
    {
        var normalizedScopeKey = (scopeType == RuleSetScopeType.Global ? string.Empty : scopeKey?.Trim() ?? string.Empty).ToLower();
        var normalizedKey = (policyKey?.Trim() ?? string.Empty).ToLower();
        return DbSet.AnyAsync(
            item => item.ScopeType == scopeType &&
                    item.ScopeKey.ToLower() == normalizedScopeKey &&
                    item.PolicyKey.ToLower() == normalizedKey,
            cancellationToken);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<RequirementPolicy>> ListByScopeAsync(
        RuleSetScopeType scopeType,
        string? scopeKey,
        CancellationToken cancellationToken = default)
    {
        var normalizedScopeKey = (scopeType == RuleSetScopeType.Global ? string.Empty : scopeKey?.Trim() ?? string.Empty).ToLower();
        return await DbSet
            .Where(item => item.ScopeType == scopeType && item.ScopeKey.ToLower() == normalizedScopeKey)
            .OrderBy(item => item.PolicyKey)
            .ToListAsync(cancellationToken);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<RequirementPolicy>> ListAllAsync(
        CancellationToken cancellationToken = default)
    {
        var items = await DbSet.AsNoTracking().ToListAsync(cancellationToken);
        return items
            .OrderBy(item => item.ScopeType)
            .ThenBy(item => item.ScopeKey, StringComparer.OrdinalIgnoreCase)
            .ThenBy(item => item.PolicyKey, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }
}

/// <summary>适用性策略 EF 仓储实现。</summary>
public sealed class ApplicabilityPolicyRepository
    : EfRepositoryBase<ApplicabilityPolicy, Guid>, IApplicabilityPolicyRepository
{
    /// <summary>注入宿主 DbContext。</summary>
    public ApplicabilityPolicyRepository(HostDbContext dbContext) : base(dbContext)
    {
    }

    /// <inheritdoc />
    public override async ValueTask<ApplicabilityPolicy?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
        => await DbSet.FirstOrDefaultAsync(item => item.Id == id, cancellationToken);

    /// <inheritdoc />
    public Task<bool> ExistsByKeyVersionAsync(
        RuleSetScopeType scopeType,
        string? scopeKey,
        string policyKey,
        string version,
        CancellationToken cancellationToken = default)
    {
        var normalizedScopeKey = (scopeType == RuleSetScopeType.Global ? string.Empty : scopeKey?.Trim() ?? string.Empty).ToLower();
        var normalizedKey = (policyKey?.Trim() ?? string.Empty).ToLower();
        var normalizedVersion = version?.Trim() ?? string.Empty;
        return DbSet.AnyAsync(
            item => item.ScopeType == scopeType &&
                    item.ScopeKey.ToLower() == normalizedScopeKey &&
                    item.PolicyKey.ToLower() == normalizedKey &&
                    item.Version == normalizedVersion,
            cancellationToken);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ApplicabilityPolicy>> ListByScopeAsync(
        RuleSetScopeType scopeType,
        string? scopeKey,
        CancellationToken cancellationToken = default)
    {
        var normalizedScopeKey = (scopeType == RuleSetScopeType.Global ? string.Empty : scopeKey?.Trim() ?? string.Empty).ToLower();
        return await DbSet
            .Where(item => item.ScopeType == scopeType && item.ScopeKey.ToLower() == normalizedScopeKey)
            .OrderBy(item => item.PolicyKey)
            .ThenBy(item => item.Version)
            .ToListAsync(cancellationToken);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ApplicabilityPolicy>> ListAllAsync(
        CancellationToken cancellationToken = default)
    {
        var items = await DbSet.AsNoTracking().ToListAsync(cancellationToken);
        return items
            .OrderBy(item => item.ScopeType)
            .ThenBy(item => item.ScopeKey, StringComparer.OrdinalIgnoreCase)
            .ThenBy(item => item.PolicyKey, StringComparer.OrdinalIgnoreCase)
            .ThenBy(item => item.Version, StringComparer.Ordinal)
            .ToArray();
    }
}
