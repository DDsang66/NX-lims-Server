using OdmNx.Host.Application.Contracts;
using OdmNx.Host.Application.Interfaces;
using OdmNx.Host.Domain.Aggregates.ParameterScopes;
using OdmNx.Host.Domain.Enums;
using OdmNx.Host.Domain.Primitives;
using OdmNx.Host.Domain.ValueObjects;

namespace OdmNx.Host.Application.Services;

/// <summary>
/// 设备/程序配置作用域应用服务：管理 ProcedureProfile 基本信息、能力、状态与参数贡献声明。
/// </summary>
public sealed class ProcedureProfileService : IProcedureProfileService
{
    private readonly IProcedureProfileRepository _repository;
    private readonly IParamDefinitionRepository _paramDefinitions;
    private readonly IUnitOfWork _unitOfWork;

    /// <summary>注入设备配置仓储、参数定义仓储与工作单元。</summary>
    public ProcedureProfileService(
        IProcedureProfileRepository repository,
        IParamDefinitionRepository paramDefinitions,
        IUnitOfWork unitOfWork)
    {
        _repository = repository ?? throw new ArgumentNullException(nameof(repository));
        _paramDefinitions = paramDefinitions ?? throw new ArgumentNullException(nameof(paramDefinitions));
        _unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
    }

    /// <summary>创建设备/程序配置。</summary>
    public async Task<Result<ProcedureProfileDto>> CreateAsync(
        CreateProcedureProfileCommand command,
        CancellationToken cancellationToken = default)
    {
        if (command is null)
            return Fail(HostErrorCodes.InvalidRequest, "Create command is required.");

        try
        {
            var id = ProcedureProfileId.Create(command.ProcedureProfileId);
            if (await _repository.ExistsAsync(id, cancellationToken))
                return Fail(HostErrorCodes.AlreadyExists, $"Procedure profile '{id.Value}' already exists.");

            var entity = ProcedureProfile.Create(
                id,
                command.Name,
                command.Description,
                command.RuleSetRef,
                command.Status,
                command.ProvidedCapabilities,
                command.SourcePriority);

            await _repository.AddAsync(entity, cancellationToken);
            await _unitOfWork.SaveChangesAsync(cancellationToken);
            return Result<ProcedureProfileDto>.Ok(ToDto(entity));
        }
        catch (DomainException ex)
        {
            return FromDomainException(ex);
        }
    }

    /// <summary>更新配置基本信息与能力集合。</summary>
    public Task<Result<ProcedureProfileDto>> UpdateAsync(
        UpdateProcedureProfileCommand command,
        CancellationToken cancellationToken = default)
    {
        if (command is null)
            return Task.FromResult(Fail(HostErrorCodes.InvalidRequest, "Update command is required."));

        return ExecuteAsync(
            command.ProcedureProfileId,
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

    /// <summary>变更配置状态。</summary>
    public Task<Result<ProcedureProfileDto>> ChangeStatusAsync(
        string profileId,
        ScopeStatus status,
        CancellationToken cancellationToken = default)
        => ExecuteAsync(
            profileId,
            entity =>
            {
                entity.ChangeStatus(status);
                return Task.FromResult<ApplicationError?>(null);
            },
            cancellationToken);

    /// <summary>查询设备/程序配置。</summary>
    public async Task<Result<ProcedureProfileDto>> GetAsync(
        string profileId,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var id = ProcedureProfileId.Create(profileId);
            var entity = await _repository.GetByIdAsync(id, cancellationToken);
            return entity is null
                ? Fail(HostErrorCodes.NotFound, $"Procedure profile '{id.Value}' was not found.")
                : Result<ProcedureProfileDto>.Ok(ToDto(entity));
        }
        catch (DomainException ex)
        {
            return FromDomainException(ex);
        }
    }

    /// <summary>新增或更新设备/程序配置参数贡献声明。</summary>
    public async Task<Result<ProcedureProfileDto>> SetContributionAsync(
        SetProcedureProfileContributionCommand command,
        CancellationToken cancellationToken = default)
    {
        if (command is null)
            return Fail(HostErrorCodes.InvalidRequest, "Set contribution command is required.");

        var paramError = await ParameterReferenceValidation.ValidateActiveParameterAsync(
            _paramDefinitions,
            command.ParamName,
            cancellationToken);
        if (paramError is not null)
            return Result<ProcedureProfileDto>.Fail(paramError);

        return await ExecuteAsync(
            command.ProcedureProfileId,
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

    /// <summary>移除设备/程序配置参数贡献声明。</summary>
    public async Task<Result<ProcedureProfileDto>> RemoveContributionAsync(
        string profileId,
        string paramName,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var id = ProcedureProfileId.Create(profileId);
            var entity = await _repository.GetByIdAsync(id, cancellationToken);
            if (entity is null)
                return Fail(HostErrorCodes.NotFound, $"Procedure profile '{id.Value}' was not found.");

            if (!entity.RemoveContribution(paramName))
            {
                return Fail(
                    HostErrorCodes.NotFound,
                    $"Contribution '{paramName}' was not found in procedure profile '{id.Value}'.");
            }

            _repository.Update(entity);
            await _unitOfWork.SaveChangesAsync(cancellationToken);
            return Result<ProcedureProfileDto>.Ok(ToDto(entity));
        }
        catch (DomainException ex)
        {
            return FromDomainException(ex);
        }
    }

    /// <summary>统一读取 → 变更 → 保存流程。</summary>
    private async Task<Result<ProcedureProfileDto>> ExecuteAsync(
        string profileId,
        Func<ProcedureProfile, Task<ApplicationError?>> action,
        CancellationToken cancellationToken)
    {
        try
        {
            var id = ProcedureProfileId.Create(profileId);
            var entity = await _repository.GetByIdAsync(id, cancellationToken);
            if (entity is null)
                return Fail(HostErrorCodes.NotFound, $"Procedure profile '{id.Value}' was not found.");

            var error = await action(entity);
            if (error is not null)
                return Result<ProcedureProfileDto>.Fail(error);

            _repository.Update(entity);
            await _unitOfWork.SaveChangesAsync(cancellationToken);
            return Result<ProcedureProfileDto>.Ok(ToDto(entity));
        }
        catch (DomainException ex)
        {
            return FromDomainException(ex);
        }
    }

    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<ProcedureProfileDto>>> ListAsync(
        CancellationToken cancellationToken = default)
    {
        var entities = await _repository.ListAsync(cancellationToken);
        return Result<IReadOnlyList<ProcedureProfileDto>>.Ok(
            entities.Select(ToDto).ToArray());
    }

    private static ProcedureProfileDto ToDto(ProcedureProfile entity)
        => new(
            entity.Id.Value,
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

    private static Result<ProcedureProfileDto> Fail(string code, string message)
        => Result<ProcedureProfileDto>.Fail(code, message);

    private static Result<ProcedureProfileDto> FromDomainException(DomainException exception)
        => Result<ProcedureProfileDto>.Fail(
            HostErrorCodes.DomainRuleViolation,
            exception.Message,
            exception.Code is null ? null : new[] { exception.Code });
}
