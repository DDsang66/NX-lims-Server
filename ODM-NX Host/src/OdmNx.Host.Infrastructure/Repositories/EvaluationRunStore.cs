using Microsoft.EntityFrameworkCore;
using OdmNx.Host.Application.Contracts;
using OdmNx.Host.Application.Interfaces;
using OdmNx.Host.Application.Services;
using OdmNx.Host.Infrastructure.Persistence;
using OdmNx.Host.Infrastructure.Persistence.Entities;

namespace OdmNx.Host.Infrastructure.Repositories;

/// <summary>中性运行记录 EF 仓储实现：append-only 写入、按 RunId 读取与摘要查询。</summary>
public sealed class EvaluationRunStore : IEvaluationRunStore
{
    private readonly HostDbContext _dbContext;

    /// <summary>注入宿主 DbContext。</summary>
    public EvaluationRunStore(HostDbContext dbContext)
    {
        _dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
    }

    /// <inheritdoc />
    public async Task AddAsync(EvaluationRunRecord record, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(record);
        var entity = new EvaluationRunEntity
        {
            RunId = record.RunId,
            TestItemId = record.TestItemId,
            BuyerId = record.BuyerId,
            StandardIdsJson = EvaluationRunJson.Serialize(record.StandardIds),
            Outcome = record.Outcome,
            ValidationStatus = record.ValidationStatus,
            RequiresManualReview = record.RequiresManualReview,
            ExternalReference = record.ExternalReference,
            RecordVersion = record.RecordVersion,
            RequestJson = record.RequestJson,
            ResultJson = record.ResultJson,
            TraceTruncated = record.TraceTruncated,
            EvaluatedAtUtc = DateTime.SpecifyKind(record.EvaluatedAtUtc, DateTimeKind.Utc),
            StoredAtUtc = DateTime.SpecifyKind(record.StoredAtUtc, DateTimeKind.Utc)
        };
        await _dbContext.Set<EvaluationRunEntity>().AddAsync(entity, cancellationToken);
        await _dbContext.SaveChangesAsync(cancellationToken);
    }

    /// <inheritdoc />
    public async Task<EvaluationRunRecord?> GetAsync(
        Guid runId,
        CancellationToken cancellationToken = default)
    {
        var entity = await _dbContext.Set<EvaluationRunEntity>()
            .AsNoTracking()
            .FirstOrDefaultAsync(item => item.RunId == runId, cancellationToken);
        return entity is null ? null : ToRecord(entity);
    }

    /// <inheritdoc />
    public async Task<EvaluationRunQueryResult> QueryAsync(
        EvaluationRunQuery query,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        var queryable = _dbContext.Set<EvaluationRunEntity>().AsNoTracking();

        if (!string.IsNullOrWhiteSpace(query.TestItemId))
        {
            var testItemId = query.TestItemId.Trim();
            queryable = queryable.Where(item => item.TestItemId == testItemId);
        }

        if (!string.IsNullOrWhiteSpace(query.BuyerId))
        {
            var buyerId = query.BuyerId.Trim();
            queryable = queryable.Where(item => item.BuyerId == buyerId);
        }

        if (!string.IsNullOrWhiteSpace(query.ExternalReference))
        {
            var externalReference = query.ExternalReference.Trim();
            queryable = queryable.Where(item => item.ExternalReference == externalReference);
        }

        if (query.Outcome.HasValue)
            queryable = queryable.Where(item => item.Outcome == query.Outcome.Value);

        if (query.ValidationStatus.HasValue)
            queryable = queryable.Where(item => item.ValidationStatus == query.ValidationStatus.Value);

        if (query.RequiresManualReview.HasValue)
            queryable = queryable.Where(item => item.RequiresManualReview == query.RequiresManualReview.Value);

        if (query.FromEvaluatedAtUtc.HasValue)
        {
            var from = DateTime.SpecifyKind(query.FromEvaluatedAtUtc.Value, DateTimeKind.Utc);
            queryable = queryable.Where(item => item.EvaluatedAtUtc >= from);
        }

        if (query.ToEvaluatedAtUtc.HasValue)
        {
            var to = DateTime.SpecifyKind(query.ToEvaluatedAtUtc.Value, DateTimeKind.Utc);
            queryable = queryable.Where(item => item.EvaluatedAtUtc <= to);
        }

        var totalCount = await queryable.CountAsync(cancellationToken);
        var limit = Math.Clamp(query.Limit, 1, 500);
        var offset = Math.Max(0, query.Offset);
        var items = await queryable
            .OrderByDescending(item => item.EvaluatedAtUtc)
            .ThenByDescending(item => item.RunId)
            .Skip(offset)
            .Take(limit)
            .Select(item => new EvaluationRunSummary(
                item.RunId,
                item.TestItemId,
                item.BuyerId,
                item.Outcome,
                item.ValidationStatus,
                item.RequiresManualReview,
                item.ExternalReference,
                item.TraceTruncated,
                item.EvaluatedAtUtc,
                item.StoredAtUtc))
            .ToListAsync(cancellationToken);

        return new EvaluationRunQueryResult(items, totalCount);
    }

    private static EvaluationRunRecord ToRecord(EvaluationRunEntity entity)
        => new(
            entity.RunId,
            entity.TestItemId,
            entity.BuyerId,
            EvaluationRunJson.Deserialize<List<string>>(entity.StandardIdsJson),
            entity.Outcome,
            entity.ValidationStatus,
            entity.RequiresManualReview,
            entity.ExternalReference,
            entity.RecordVersion,
            entity.RequestJson,
            entity.ResultJson,
            entity.TraceTruncated,
            DateTime.SpecifyKind(entity.EvaluatedAtUtc, DateTimeKind.Utc),
            DateTime.SpecifyKind(entity.StoredAtUtc, DateTimeKind.Utc));
}
