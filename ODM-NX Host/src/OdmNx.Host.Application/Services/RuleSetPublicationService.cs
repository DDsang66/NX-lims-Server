using OdmNx.Host.Application.Contracts;
using OdmNx.Host.Application.Interfaces;
using OdmNx.Host.Domain.Aggregates.Publications;
using OdmNx.Host.Domain.Enums;
using OdmNx.Host.Domain.Primitives;

namespace OdmNx.Host.Application.Services;

/// <summary>
/// 作用域化规则集发布应用服务：创建/更新草稿、Core 静态校验、发布、启用（旧 Active 自动归档）、归档与查询。
/// </summary>
public sealed class RuleSetPublicationService : IRuleSetPublicationService
{
    private readonly IRuleSetPublicationRepository _repository;
    private readonly IClock _clock;
    private readonly IUnitOfWork _unitOfWork;

    /// <summary>注入发布仓储、时钟与工作单元。</summary>
    public RuleSetPublicationService(
        IRuleSetPublicationRepository repository,
        IClock clock,
        IUnitOfWork unitOfWork)
    {
        _repository = repository ?? throw new ArgumentNullException(nameof(repository));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
    }

    /// <summary>创建规则集发布草稿并执行 Core 静态校验。</summary>
    public async Task<Result<RuleSetPublicationDto>> CreateAsync(
        CreateRuleSetPublicationCommand command,
        CancellationToken cancellationToken = default)
    {
        if (command is null)
            return Fail(HostErrorCodes.InvalidRequest, "Create command is required.");

        try
        {
            var entity = RuleSetPublication.Create(
                command.ScopeType,
                command.ScopeKey,
                command.Version,
                command.SchemaVersion,
                command.RuleSetJson);

            var validationErrors = CoreRuleSetJson.ValidateRuleSet(
                entity.Version,
                entity.SchemaVersion,
                command.RuleSetJson);
            if (validationErrors.Count > 0)
            {
                return Result<RuleSetPublicationDto>.Fail(
                    HostErrorCodes.DomainRuleViolation,
                    "Rule set validation failed.",
                    validationErrors);
            }

            if (await _repository.ExistsReferenceAsync(entity.Reference, cancellationToken))
            {
                return Fail(
                    HostErrorCodes.AlreadyExists,
                    $"Rule set publication '{entity.Reference}' already exists.");
            }

            await _repository.AddAsync(entity, cancellationToken);
            await _unitOfWork.SaveChangesAsync(cancellationToken);
            return Result<RuleSetPublicationDto>.Ok(ToDto(entity));
        }
        catch (DomainException ex)
        {
            return FromDomainException(ex);
        }
    }

    /// <summary>更新草稿内容并重新执行 Core 静态校验。</summary>
    public async Task<Result<RuleSetPublicationDto>> UpdateContentAsync(
        UpdateRuleSetPublicationContentCommand command,
        CancellationToken cancellationToken = default)
    {
        if (command is null)
            return Fail(HostErrorCodes.InvalidRequest, "Update content command is required.");

        try
        {
            var entity = await _repository.GetByIdAsync(command.Id, cancellationToken);
            if (entity is null)
                return Fail(HostErrorCodes.NotFound, $"Rule set publication '{command.Id}' was not found.");

            var validationErrors = CoreRuleSetJson.ValidateRuleSet(
                entity.Version,
                entity.SchemaVersion,
                command.RuleSetJson);
            if (validationErrors.Count > 0)
            {
                return Result<RuleSetPublicationDto>.Fail(
                    HostErrorCodes.DomainRuleViolation,
                    "Rule set validation failed.",
                    validationErrors);
            }

            entity.UpdateDraftContent(command.RuleSetJson);
            _repository.Update(entity);
            await _unitOfWork.SaveChangesAsync(cancellationToken);
            return Result<RuleSetPublicationDto>.Ok(ToDto(entity));
        }
        catch (DomainException ex)
        {
            return FromDomainException(ex);
        }
    }

    /// <summary>发布草稿。</summary>
    public Task<Result<RuleSetPublicationDto>> PublishAsync(
        RuleSetPublicationActionCommand command,
        CancellationToken cancellationToken = default)
    {
        if (command is null)
            return Task.FromResult(Fail(HostErrorCodes.InvalidRequest, "Publish command is required."));

        return ExecuteAsync(
            command.Id,
            entity => entity.Publish(_clock.UtcNow, command.Actor),
            cancellationToken);
    }

    /// <summary>启用已发布快照；同作用域旧 Active 自动归档。</summary>
    public async Task<Result<RuleSetPublicationDto>> ActivateAsync(
        RuleSetPublicationActionCommand command,
        CancellationToken cancellationToken = default)
    {
        if (command is null)
            return Fail(HostErrorCodes.InvalidRequest, "Activate command is required.");

        try
        {
            var entity = await _repository.GetByIdAsync(command.Id, cancellationToken);
            if (entity is null)
                return Fail(HostErrorCodes.NotFound, $"Rule set publication '{command.Id}' was not found.");

            var previousActive = await _repository.GetActiveAsync(entity.ScopeType, entity.ScopeKey, cancellationToken);
            if (previousActive is not null && previousActive.Id != entity.Id)
            {
                previousActive.Archive();
                _repository.Update(previousActive);
            }

            entity.Activate(_clock.UtcNow, command.Actor);
            _repository.Update(entity);
            await _unitOfWork.SaveChangesAsync(cancellationToken);
            return Result<RuleSetPublicationDto>.Ok(ToDto(entity));
        }
        catch (DomainException ex)
        {
            return FromDomainException(ex);
        }
    }

    /// <summary>归档发布快照。</summary>
    public Task<Result<RuleSetPublicationDto>> ArchiveAsync(
        Guid id,
        CancellationToken cancellationToken = default)
        => ExecuteAsync(id, entity => entity.Archive(), cancellationToken);

    /// <summary>查询规则集发布快照元数据。</summary>
    public async Task<Result<RuleSetPublicationDto>> GetAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var entity = await _repository.GetByIdAsync(id, cancellationToken);
        return entity is null
            ? Fail(HostErrorCodes.NotFound, $"Rule set publication '{id}' was not found.")
            : Result<RuleSetPublicationDto>.Ok(ToDto(entity));
    }

    private async Task<Result<RuleSetPublicationDto>> ExecuteAsync(
        Guid id,
        Action<RuleSetPublication> action,
        CancellationToken cancellationToken)
    {
        try
        {
            var entity = await _repository.GetByIdAsync(id, cancellationToken);
            if (entity is null)
                return Fail(HostErrorCodes.NotFound, $"Rule set publication '{id}' was not found.");

            action(entity);
            _repository.Update(entity);
            await _unitOfWork.SaveChangesAsync(cancellationToken);
            return Result<RuleSetPublicationDto>.Ok(ToDto(entity));
        }
        catch (DomainException ex)
        {
            return FromDomainException(ex);
        }
    }

    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<RuleSetPublicationDto>>> ListAsync(
        RuleSetScopeType? scopeType = null,
        string? scopeKey = null,
        RuleSetPublicationStatus? status = null,
        CancellationToken cancellationToken = default)
    {
        var entities = await _repository.ListAsync(scopeType, scopeKey, status, cancellationToken);
        return Result<IReadOnlyList<RuleSetPublicationDto>>.Ok(
            entities.Select(ToDto).ToArray());
    }

    private static RuleSetPublicationDto ToDto(RuleSetPublication entity)
        => new(
            entity.Id,
            entity.Reference,
            entity.ScopeType,
            entity.ScopeKey,
            entity.Version,
            entity.SchemaVersion,
            entity.ContentHash,
            entity.Status,
            entity.PublishedAtUtc,
            entity.PublishedBy,
            entity.ActivatedAtUtc,
            entity.ActivatedBy,
            entity.CreatedAtUtc,
            entity.UpdatedAtUtc);

    private static Result<RuleSetPublicationDto> Fail(string code, string message)
        => Result<RuleSetPublicationDto>.Fail(code, message);

    private static Result<RuleSetPublicationDto> FromDomainException(DomainException exception)
        => Result<RuleSetPublicationDto>.Fail(
            HostErrorCodes.DomainRuleViolation,
            exception.Message,
            exception.Code is null ? null : new[] { exception.Code });
}
