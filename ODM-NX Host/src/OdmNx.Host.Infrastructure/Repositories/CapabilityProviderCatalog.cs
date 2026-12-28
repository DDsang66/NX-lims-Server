using Microsoft.EntityFrameworkCore;
using OdmNx.Host.Application.Contracts;
using OdmNx.Host.Application.Interfaces;
using OdmNx.Host.Domain.Aggregates.ParameterScopes;
using OdmNx.Host.Domain.Primitives;
using OdmNx.Host.Domain.ValueObjects;
using OdmNx.Host.Infrastructure.Persistence;

namespace OdmNx.Host.Infrastructure.Repositories;

/// <summary>
/// 能力提供者目录 EF 实现：把 Standard / StandardFamily / ProcedureProfile 的
/// ProvidedCapabilities、贡献声明与规则集引用投影为应用层只读描述，不泄露 EF 实体。
/// </summary>
public sealed class CapabilityProviderCatalog : ICapabilityProviderCatalog
{
    private readonly HostDbContext _dbContext;

    /// <summary>注入宿主 DbContext。</summary>
    public CapabilityProviderCatalog(HostDbContext dbContext)
    {
        _dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<CapabilityProviderDescriptor>> ListByCapabilityAsync(
        string capability,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(capability))
            return Array.Empty<CapabilityProviderDescriptor>();

        var normalized = capability.Trim();
        var standards = await _dbContext.Set<Standard>()
            .AsNoTracking()
            .Include(standard => standard.ProvidedParameters)
            .ToListAsync(cancellationToken);
        var families = await _dbContext.Set<StandardFamily>()
            .AsNoTracking()
            .Include(family => family.ProvidedParameters)
            .ToListAsync(cancellationToken);
        var profiles = await _dbContext.Set<ProcedureProfile>()
            .AsNoTracking()
            .Include(profile => profile.ProvidedParameters)
            .ToListAsync(cancellationToken);

        var results = new List<CapabilityProviderDescriptor>();
        results.AddRange(standards
            .Where(standard => standard.ProvidedCapabilities.Any(item =>
                string.Equals(item, normalized, StringComparison.OrdinalIgnoreCase)))
            .Select(Describe));
        results.AddRange(families
            .Where(family => family.ProvidedCapabilities.Any(item =>
                string.Equals(item, normalized, StringComparison.OrdinalIgnoreCase)))
            .Select(Describe));
        results.AddRange(profiles
            .Where(profile => profile.ProvidedCapabilities.Any(item =>
                string.Equals(item, normalized, StringComparison.OrdinalIgnoreCase)))
            .Select(Describe));

        return results;
    }

    /// <inheritdoc />
    public async Task<CapabilityProviderDescriptor?> GetAsync(
        CapabilityProviderKind kind,
        string scopeKey,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(scopeKey))
            return null;

        try
        {
            switch (kind)
            {
                case CapabilityProviderKind.Standard:
                {
                    var id = StandardId.Create(scopeKey);
                    var entity = await _dbContext.Set<Standard>()
                        .AsNoTracking()
                        .Include(standard => standard.ProvidedParameters)
                        .FirstOrDefaultAsync(standard => standard.Id == id, cancellationToken);
                    return entity is null ? null : Describe(entity);
                }

                case CapabilityProviderKind.StandardFamily:
                {
                    var id = StandardFamilyId.Create(scopeKey);
                    var entity = await _dbContext.Set<StandardFamily>()
                        .AsNoTracking()
                        .Include(family => family.ProvidedParameters)
                        .FirstOrDefaultAsync(family => family.Id == id, cancellationToken);
                    return entity is null ? null : Describe(entity);
                }

                case CapabilityProviderKind.ProcedureProfile:
                {
                    var id = ProcedureProfileId.Create(scopeKey);
                    var entity = await _dbContext.Set<ProcedureProfile>()
                        .AsNoTracking()
                        .Include(profile => profile.ProvidedParameters)
                        .FirstOrDefaultAsync(profile => profile.Id == id, cancellationToken);
                    return entity is null ? null : Describe(entity);
                }

                default:
                    return null;
            }
        }
        catch (DomainException)
        {
            return null;
        }
    }

    private static CapabilityProviderDescriptor Describe(Standard standard)
        => new(
            CapabilityProviderKind.Standard,
            standard.Id.Value,
            standard.Name,
            standard.Status,
            standard.RuleSetRef,
            standard.ProvidedCapabilities.ToArray(),
            DescribeParameters(standard.ProvidedParameters),
            standard.SourcePriority);

    private static CapabilityProviderDescriptor Describe(StandardFamily family)
        => new(
            CapabilityProviderKind.StandardFamily,
            family.Id.Value,
            family.Name,
            family.Status,
            family.RuleSetRef,
            family.ProvidedCapabilities.ToArray(),
            DescribeParameters(family.ProvidedParameters),
            family.SourcePriority);

    private static CapabilityProviderDescriptor Describe(ProcedureProfile profile)
        => new(
            CapabilityProviderKind.ProcedureProfile,
            profile.Id.Value,
            profile.Name,
            profile.Status,
            profile.RuleSetRef,
            profile.ProvidedCapabilities.ToArray(),
            DescribeParameters(profile.ProvidedParameters),
            profile.SourcePriority);

    private static IReadOnlyList<CapabilityProviderParameterDescriptor> DescribeParameters(
        IEnumerable<StandardParameterContribution> contributions)
        => contributions
            .Select(contribution => new CapabilityProviderParameterDescriptor(
                contribution.ParamName,
                contribution.IsDefaultProducer,
                contribution.Priority,
                contribution.RequiredInputs.ToArray(),
                contribution.IsSealed,
                contribution.IsEligibleAsCondition))
            .ToArray();
}
