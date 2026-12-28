using OdmNx.Host.Application.Contracts;
using OdmNx.Host.Application.Interfaces;
using OdmNx.Host.Domain.Aggregates.ParameterScopes;
using OdmNx.Host.Domain.Enums;
using OdmNx.Host.Domain.Primitives;
using OdmNx.Host.Domain.ValueObjects;

namespace OdmNx.Host.Application.Services;

/// <summary>
/// 标准族作用域应用服务：管理 StandardFamily 基本信息、能力、状态与参数贡献声明。
/// </summary>
public sealed class StandardFamilyService : IStandardFamilyService
{
    private readonly IStandardFamilyRepository _repository;
    private readonly IParamDefinitionRepository _paramDefinitions;
    private readonly IUnitOfWork _unitOfWork;

    /// <summary>注入标准族仓储、参数定义仓储与工作单元。</summary>
    public StandardFamilyService(
        IStandardFamilyRepository repository,
        IParamDefinitionRepository paramDefinitions,
        IUnitOfWork unitOfWork)
    {
        _repository = repository ?? throw new ArgumentNullException(nameof(repository));
        _paramDefinitions = paramDefinitions ?? throw new ArgumentNullException(nameof(paramDefinitions));
        _unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
    }

    /// <summary>创建标准族。</summary>
    public async Task<Result<StandardFamilyDto>> CreateAsync(
        CreateStandardFamilyCommand command,
        CancellationToken cancellationToken = default)
    {
        if (command is null)
            return Fail(HostErrorCodes.InvalidRequest, "Create command is required.");

        try
        {
            var id = StandardFamilyId.Create(command.StandardFamilyId);
            if (await _repository.ExistsAsync(id, cancellationToken))
                return Fail(HostErrorCodes.AlreadyExists, $"Standard family '{id.Value}' already exists.");

            var entity = StandardFamily.Create(
                id,
                command.Name,
                command.Description,
                command.RuleSetRef,
                command.Status,
                command.ProvidedCapabilities,
                command.SourcePriority);

            await _repository.AddAsync(entity, cancellationToken);
            await _unitOfWork.SaveChangesAsync(cancellationToken);
            return Result<StandardFamilyDto>.Ok(ToDto(entity));
        }
        catch (DomainException ex)
        {
            return FromDomainException(ex);
        }
    }

    /// <summary>更新标准族基本信息与能力集合。</summary>
    public Task<Result<StandardFamilyDto>> UpdateAsync(
        UpdateStandardFamilyCommand command,
        CancellationToken cancellationToken = default)
    {
        if (command is null)
            return Task.FromResult(Fail(HostErrorCodes.InvalidRequest, "Update command is required."));

        return ExecuteAsync(
            command.StandardFamilyId,
            entity =>
            {
                entity.UpdateBasicInfo(
                    command.Name,
                    command.Description,
                    command.RuleSetRef,
                    command.ProvidedCapabilities,
                    command.SourcePriority);
                return Task.FromResult<ApplicationError?>(null);
            },
            cancellationToken);
    }

    /// <summary>变更标准族状态。</summary>
    public Task<Result<StandardFamilyDto>> ChangeStatusAsync(
        string familyId,
        ScopeStatus status,
        CancellationToken cancellationToken = default)
        => ExecuteAsync(
            familyId,
            entity =>
            {
                entity.ChangeStatus(status);
                return Task.FromResult<ApplicationError?>(null);
            },
            cancellationToken);

    /// <summary>查询标准族。</summary>
    public async Task<Result<StandardFamilyDto>> GetAsync(
        string familyId,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var id = StandardFamilyId.Create(familyId);
            var entity = await _repository.GetByIdAsync(id, cancellationToken);
            return entity is null
                ? Fail(HostErrorCodes.NotFound, $"Standard family '{id.Value}' was not found.")
                : Result<StandardFamilyDto>.Ok(ToDto(entity));
        }
        catch (DomainException ex)
        {
            return FromDomainException(ex);
        }
    }

    /// <summary>新增或更新标准族参数贡献声明。</summary>
    public async Task<Result<StandardFamilyDto>> SetContributionAsync(
        SetStandardFamilyContributionCommand command,
        CancellationToken cancellationToken = default)
    {
        if (command is null)
            return Fail(HostErrorCodes.InvalidRequest, "Set contribution command is required.");

        var paramError = await ParameterReferenceValidation.ValidateActiveParameterAsync(
            _paramDefinitions,
            command.ParamName,
            cancellationToken);
        if (paramError is not null)
            return Result<StandardFamilyDto>.Fail(paramError);

        return await ExecuteAsync(
            command.StandardFamilyId,
            entity =>
            {
                entity.SetContribution(
                    command.ParamName,
                    command.IsDefaultProducer,
                    command.Priority,
                    command.RequiredInputs,
                    command.IsSealed,
                    command.IsEligibleAsCondition);
                return Task.FromResult<ApplicationError?>(null);
            },
            cancellationToken);
    }

    /// <summary>移除标准族参数贡献声明。</summary>
    public async Task<Result<StandardFamilyDto>> RemoveContributionAsync(
        string familyId,
        string paramName,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var id = StandardFamilyId.Create(familyId);
            var entity = await _repository.GetByIdAsync(id, cancellationToken);
            if (entity is null)
                return Fail(HostErrorCodes.NotFound, $"Standard family '{id.Value}' was not found.");

            if (!entity.RemoveContribution(paramName))
            {
                return Fail(
                    HostErrorCodes.NotFound,
                    $"Contribution '{paramName}' was not found in standard family '{id.Value}'.");
            }

            _repository.Update(entity);
            await _unitOfWork.SaveChangesAsync(cancellationToken);
            return Result<StandardFamilyDto>.Ok(ToDto(entity));
        }
        catch (DomainException ex)
        {
            return FromDomainException(ex);
        }
    }

    /// <summary>统一读取 → 变更 → 保存流程。</summary>
    private async Task<Result<StandardFamilyDto>> ExecuteAsync(
        string familyId,
        Func<StandardFamily, Task<ApplicationError?>> action,
        CancellationToken cancellationToken)
    {
        try
        {
            var id = StandardFamilyId.Create(familyId);
            var entity = await _repository.GetByIdAsync(id, cancellationToken);
            if (entity is null)
                return Fail(HostErrorCodes.NotFound, $"Standard family '{id.Value}' was not found.");

            var error = await action(entity);
            if (error is not null)
                return Result<StandardFamilyDto>.Fail(error);

            _repository.Update(entity);
            await _unitOfWork.SaveChangesAsync(cancellationToken);
            return Result<StandardFamilyDto>.Ok(ToDto(entity));
        }
        catch (DomainException ex)
        {
            return FromDomainException(ex);
        }
    }

    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<StandardFamilyDto>>> ListAsync(
        CancellationToken cancellationToken = default)
    {
        var entities = await _repository.ListAsync(cancellationToken);
        return Result<IReadOnlyList<StandardFamilyDto>>.Ok(
            entities.Select(ToDto).ToArray());
    }

    private static StandardFamilyDto ToDto(StandardFamily entity)
        => new(
            entity.Id.Value,
            entity.Code,
            entity.Name,
            entity.Description,
            entity.RuleSetRef,
            entity.Status,
            entity.ProvidedCapabilities.ToArray(),
            entity.ProvidedParameters.Select(c => new StandardParameterContributionDto(
                c.ParamName,
                c.IsDefaultProducer,
                c.Priority,
                c.RequiredInputs.ToArray(),
                c.IsSealed,
                c.IsEligibleAsCondition)).ToArray(),
            entity.CreatedAtUtc,
            entity.UpdatedAtUtc,
            entity.SourcePriority);

    private static Result<StandardFamilyDto> Fail(string code, string message)
        => Result<StandardFamilyDto>.Fail(code, message);

    private static Result<StandardFamilyDto> FromDomainException(DomainException exception)
        => Result<StandardFamilyDto>.Fail(
            HostErrorCodes.DomainRuleViolation,
            exception.Message,
            exception.Code is null ? null : new[] { exception.Code });
}
