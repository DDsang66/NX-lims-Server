using Microsoft.EntityFrameworkCore;
using OdmNx.Host.Application.Interfaces;
using OdmNx.Host.Domain.Aggregates.Authoring;
using OdmNx.Host.Infrastructure.Persistence;

namespace OdmNx.Host.Infrastructure.Repositories;

/// <summary>规则集可编辑源文档 EF 仓储实现。</summary>
public sealed class RuleSetAuthoringDocumentRepository
    : EfRepositoryBase<RuleSetAuthoringDocument, Guid>, IRuleSetAuthoringDocumentRepository
{
    /// <summary>注入宿主 DbContext。</summary>
    public RuleSetAuthoringDocumentRepository(HostDbContext dbContext) : base(dbContext)
    {
    }

    /// <inheritdoc />
    public override async ValueTask<RuleSetAuthoringDocument?> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default)
        => await DbSet.FirstOrDefaultAsync(item => item.Id == id, cancellationToken);

    /// <inheritdoc />
    public Task<RuleSetAuthoringDocument?> GetByPublicationIdAsync(
        Guid publicationId,
        CancellationToken cancellationToken = default)
        => DbSet.FirstOrDefaultAsync(item => item.RuleSetPublicationId == publicationId, cancellationToken);
}
