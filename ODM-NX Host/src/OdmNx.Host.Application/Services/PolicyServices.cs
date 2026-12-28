using OdmNx.Host.Application.Contracts;
using OdmNx.Host.Application.Interfaces;
using OdmNx.Host.Domain.Aggregates.Policies;
using OdmNx.Host.Domain.Enums;
using OdmNx.Host.Domain.Primitives;

namespace OdmNx.Host.Application.Services;

/// <summary>
/// 需求策略应用服务：管理 RequirementPolicy 与其关联的已发布规则集快照。
/// </summary>
public sealed class RequirementPolicyService : IRequirementPolicyService
{
    private readonly IRequirementPolicyRepository _repository;
    private readonly IRuleSetPublicationRepository _publications;
    private readonly IUnitOfWork _unitOfWork;

    /// <summary>注入需求策略仓储、规则集发布仓储与工作单元。</summary>
    public RequirementPolicyService(
        IRequirementPolicyRepository repository,
        IRuleSetPublicationRepository publications,
        IUnitOfWork unitOfWork)
    {
        _repository = repository ?? throw new ArgumentNullException(nameof(repository));
        _publications = publications ?? throw new ArgumentNullException(nameof(publications));
        _unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
    }

    /// <summary>创建需求策略；校验关联规则集存在且已发布/启用。</summary>
    public async Task<Result<RequirementPolicyDto>> CreateAsync(
        CreateRequirementPolicyCommand command,
        CancellationToken cancellationToken = default)
    {
        if (command is null)
            return Fail(HostErrorCodes.InvalidRequest, "Create command is required.");

        try
        {
            var publicationError = await ValidatePublicationAsync(command.RuleSetPublicationId, cancellationToken);
            if (publicationError is not null)
                return Result<RequirementPolicyDto>.Fail(publicationError);

            var duplicate = await _repository.ExistsByKeyAsync(
                command.ScopeType,
                command.ScopeKey,
                command.PolicyKey,
                cancellationToken);
            if (duplicate)
            {
                return Fail(
                    HostErrorCodes.AlreadyExists,
                    $"Requirement policy '{command.PolicyKey}' already exists in the scope.");
            }

            var entity = RequirementPolicy.Create(
                command.PolicyKey,
                command.ScopeType,
                command.ScopeKey,
                command.RuleSetPublicationId,
                command.IsEnabled);

            await _repository.AddAsync(entity, cancellationToken);
            await _unitOfWork.SaveChangesAsync(cancellationToken);
            return Result<RequirementPolicyDto>.Ok(ToDto(entity));
        }
        catch (DomainException ex)
        {
            return FromDomainException(ex);
        }
    }

    /// <summary>更新需求策略关联规则集与启用状态。</summary>
    public async Task<Result<RequirementPolicyDto>> UpdateAsync(
        UpdateRequirementPolicyCommand command,
        CancellationToken cancellationToken = default)
    {
        if (command is null)
            return Fail(HostErrorCodes.InvalidRequest, "Update command is required.");

        try
        {
            var entity = await _repository.GetByIdAsync(command.Id, cancellationToken);
            if (entity is null)
                return Fail(HostErrorCodes.NotFound, $"Requirement policy '{command.Id}' was not found.");

            var publicationError = await ValidatePublicationAsync(command.RuleSetPublicationId, cancellationToken);
            if (publicationError is not null)
                return Result<RequirementPolicyDto>.Fail(publicationError);

            entity.Update(command.RuleSetPublicationId, command.IsEnabled);
            _repository.Update(entity);
            await _unitOfWork.SaveChangesAsync(cancellationToken);
            return Result<RequirementPolicyDto>.Ok(ToDto(entity));
        }
        catch (DomainException ex)
        {
            return FromDomainException(ex);
        }
    }

    /// <summary>变更需求策略状态。</summary>
    public Task<Result<RequirementPolicyDto>> ChangeStatusAsync(
        Guid id,
        ScopeStatus status,
        CancellationToken cancellationToken = default)
        => ExecuteAsync(id, entity => entity.ChangeStatus(status), cancellationToken);

    /// <summary>查询需求策略。</summary>
    public async Task<Result<RequirementPolicyDto>> GetAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var entity = await _repository.GetByIdAsync(id, cancellationToken);
        return entity is null
            ? Fail(HostErrorCodes.NotFound, $"Requirement policy '{id}' was not found.")
            : Result<RequirementPolicyDto>.Ok(ToDto(entity));
    }

    private async Task<Result<RequirementPolicyDto>> ExecuteAsync(
        Guid id,
        Action<RequirementPolicy> action,
        CancellationToken cancellationToken)
    {
        try
        {
            var entity = await _repository.GetByIdAsync(id, cancellationToken);
            if (entity is null)
                return Fail(HostErrorCodes.NotFound, $"Requirement policy '{id}' was not found.");

            action(entity);
            _repository.Update(entity);
            await _unitOfWork.SaveChangesAsync(cancellationToken);
            return Result<RequirementPolicyDto>.Ok(ToDto(entity));
        }
        catch (DomainException ex)
        {
            return FromDomainException(ex);
        }
    }

    private async Task<ApplicationError?> ValidatePublicationAsync(
        Guid publicationId,
        CancellationToken cancellationToken)
    {
        var publication = await _publications.GetByIdAsync(publicationId, cancellationToken);
        if (publication is null)
        {
            return new ApplicationError(
                HostErrorCodes.NotFound,
                $"Rule set publication '{publicationId}' was not found.");
        }

        if (publication.Status is not (RuleSetPublicationStatus.Published or RuleSetPublicationStatus.Active))
        {
            return new ApplicationError(
                HostErrorCodes.DomainRuleViolation,
                $"Rule set publication '{publication.Reference}' must be published or active (current: {publication.Status}).");
        }

        return null;
    }

    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<RequirementPolicyDto>>> ListByScopeAsync(
        RuleSetScopeType scopeType,
        string? scopeKey,
        CancellationToken cancellationToken = default)
    {
        var entities = await _repository.ListByScopeAsync(scopeType, scopeKey, cancellationToken);
        return Result<IReadOnlyList<RequirementPolicyDto>>.Ok(
            entities.Select(ToDto).ToArray());
    }

    private static RequirementPolicyDto ToDto(RequirementPolicy entity)
        => new(
            entity.Id,
            entity.PolicyKey,
            entity.ScopeType,
            entity.ScopeKey,
            entity.RuleSetPublicationId,
            entity.IsEnabled,
            entity.Status,
            entity.CreatedAtUtc,
            entity.UpdatedAtUtc);

    private static Result<RequirementPolicyDto> Fail(string code, string message)
        => Result<RequirementPolicyDto>.Fail(code, message);

    private static Result<RequirementPolicyDto> FromDomainException(DomainException exception)
        => Result<RequirementPolicyDto>.Fail(
            HostErrorCodes.DomainRuleViolation,
            exception.Message,
            exception.Code is null ? null : new[] { exception.Code });
}

/// <summary>
/// 适用性策略应用服务：管理 ApplicabilityPolicy（校验 Core 条件 JSON）。
/// </summary>
public sealed class ApplicabilityPolicyService : IApplicabilityPolicyService
{
    private readonly IApplicabilityPolicyRepository _repository;
    private readonly IUnitOfWork _unitOfWork;

    /// <summary>注入适用性策略仓储与工作单元。</summary>
    public ApplicabilityPolicyService(
        IApplicabilityPolicyRepository repository,
        IUnitOfWork unitOfWork)
    {
        _repository = repository ?? throw new ArgumentNullException(nameof(repository));
        _unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
    }

    /// <summary>创建适用性策略并校验 Core 条件 JSON。</summary>
    public async Task<Result<ApplicabilityPolicyDto>> CreateAsync(
        CreateApplicabilityPolicyCommand command,
        CancellationToken cancellationToken = default)
    {
        if (command is null)
            return Fail(HostErrorCodes.InvalidRequest, "Create command is required.");

        var conditionErrors = CoreRuleSetJson.ValidateCondition(command.ConditionJson);
        if (conditionErrors.Count > 0)
        {
            return Result<ApplicabilityPolicyDto>.Fail(
                HostErrorCodes.DomainRuleViolation,
                "Condition JSON validation failed.",
                conditionErrors);
        }

        try
        {
            var entity = ApplicabilityPolicy.Create(
                command.PolicyKey,
                command.ScopeType,
                command.ScopeKey,
                command.TargetType,
                command.TargetKey,
                command.ConditionJson,
                command.Outcome,
                command.ReasonCode,
                command.ReasonText,
                command.Version);

            if (await _repository.ExistsByKeyVersionAsync(
                    entity.ScopeType,
                    entity.ScopeKey,
                    entity.PolicyKey,
                    entity.Version,
                    cancellationToken))
            {
                return Fail(
                    HostErrorCodes.AlreadyExists,
                    $"Applicability policy '{entity.PolicyKey}' version '{entity.Version}' already exists in the scope.");
            }

            await _repository.AddAsync(entity, cancellationToken);
            await _unitOfWork.SaveChangesAsync(cancellationToken);
            return Result<ApplicabilityPolicyDto>.Ok(ToDto(entity));
        }
        catch (DomainException ex)
        {
            return FromDomainException(ex);
        }
    }

    /// <summary>更新适用性策略并校验 Core 条件 JSON。</summary>
    public async Task<Result<ApplicabilityPolicyDto>> UpdateAsync(
        UpdateApplicabilityPolicyCommand command,
        CancellationToken cancellationToken = default)
    {
        if (command is null)
            return Fail(HostErrorCodes.InvalidRequest, "Update command is required.");

        var conditionErrors = CoreRuleSetJson.ValidateCondition(command.ConditionJson);
        if (conditionErrors.Count > 0)
        {
            return Result<ApplicabilityPolicyDto>.Fail(
                HostErrorCodes.DomainRuleViolation,
                "Condition JSON validation failed.",
                conditionErrors);
        }

        try
        {
            var entity = await _repository.GetByIdAsync(command.Id, cancellationToken);
            if (entity is null)
                return Fail(HostErrorCodes.NotFound, $"Applicability policy '{command.Id}' was not found.");

            entity.Update(
                command.TargetType,
                command.TargetKey,
                command.ConditionJson,
                command.Outcome,
                command.ReasonCode,
                command.ReasonText);
            _repository.Update(entity);
            await _unitOfWork.SaveChangesAsync(cancellationToken);
            return Result<ApplicabilityPolicyDto>.Ok(ToDto(entity));
        }
        catch (DomainException ex)
        {
            return FromDomainException(ex);
        }
    }

    /// <summary>变更适用性策略状态。</summary>
    public Task<Result<ApplicabilityPolicyDto>> ChangeStatusAsync(
        Guid id,
        ScopeStatus status,
        CancellationToken cancellationToken = default)
    {
        return ExecuteAsync(id, entity => entity.ChangeStatus(status), cancellationToken);
    }

    /// <summary>查询适用性策略。</summary>
    public async Task<Result<ApplicabilityPolicyDto>> GetAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var entity = await _repository.GetByIdAsync(id, cancellationToken);
        return entity is null
            ? Fail(HostErrorCodes.NotFound, $"Applicability policy '{id}' was not found.")
            : Result<ApplicabilityPolicyDto>.Ok(ToDto(entity));
    }

    private async Task<Result<ApplicabilityPolicyDto>> ExecuteAsync(
        Guid id,
        Action<ApplicabilityPolicy> action,
        CancellationToken cancellationToken)
    {
        try
        {
            var entity = await _repository.GetByIdAsync(id, cancellationToken);
            if (entity is null)
                return Fail(HostErrorCodes.NotFound, $"Applicability policy '{id}' was not found.");

            action(entity);
            _repository.Update(entity);
            await _unitOfWork.SaveChangesAsync(cancellationToken);
            return Result<ApplicabilityPolicyDto>.Ok(ToDto(entity));
        }
        catch (DomainException ex)
        {
            return FromDomainException(ex);
        }
    }

    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<ApplicabilityPolicyDto>>> ListByScopeAsync(
        RuleSetScopeType scopeType,
        string? scopeKey,
        CancellationToken cancellationToken = default)
    {
        var entities = await _repository.ListByScopeAsync(scopeType, scopeKey, cancellationToken);
        return Result<IReadOnlyList<ApplicabilityPolicyDto>>.Ok(
            entities.Select(ToDto).ToArray());
    }

    private static ApplicabilityPolicyDto ToDto(ApplicabilityPolicy entity)
        => new(
            entity.Id,
            entity.PolicyKey,
            entity.ScopeType,
            entity.ScopeKey,
            entity.TargetType,
            entity.TargetKey,
            entity.ConditionJson,
            entity.Outcome,
            entity.ReasonCode,
            entity.ReasonText,
            entity.Version,
            entity.Status,
            entity.CreatedAtUtc,
            entity.UpdatedAtUtc);

    private static Result<ApplicabilityPolicyDto> Fail(string code, string message)
        => Result<ApplicabilityPolicyDto>.Fail(code, message);

    private static Result<ApplicabilityPolicyDto> FromDomainException(DomainException exception)
        => Result<ApplicabilityPolicyDto>.Fail(
            HostErrorCodes.DomainRuleViolation,
            exception.Message,
            exception.Code is null ? null : new[] { exception.Code });
}
