using OdmNx.Host.Application.Contracts;
using OdmNx.Host.Application.Interfaces;
using OdmNx.Host.Domain.Aggregates.ParameterScopes;
using OdmNx.Host.Domain.Enums;
using OdmNx.Host.Domain.Primitives;
using OdmNx.Host.Domain.ValueObjects;

namespace OdmNx.Host.Application.Services;

/// <summary>
/// 标准作用域应用服务：管理 Standard 基本信息、能力、状态与参数贡献声明。
/// </summary>
public sealed class StandardService : IStandardService
{
    private readonly IStandardRepository _repository;
    private readonly IStandardFamilyRepository _families;
    private readonly IParamDefinitionRepository _paramDefinitions;
    private readonly IUnitOfWork _unitOfWork;

    /// <summary>注入标准仓储、标准族仓储、参数定义仓储与工作单元。</summary>
    public StandardService(
        IStandardRepository repository,
        IStandardFamilyRepository families,
        IParamDefinitionRepository paramDefinitions,
        IUnitOfWork unitOfWork)
    {
        _repository = repository ?? throw new ArgumentNullException(nameof(repository));
        _families = families ?? throw new ArgumentNullException(nameof(families));
        _paramDefinitions = paramDefinitions ?? throw new ArgumentNullException(nameof(paramDefinitions));
        _unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
    }

    /// <summary>创建标准；标识重复或所属标准族不存在时返回失败。</summary>
    public async Task<Result<StandardDto>> CreateAsync(
        CreateStandardCommand command,
        CancellationToken cancellationToken = default)
    {
        if (command is null)
            return Fail(HostErrorCodes.InvalidRequest, "Create command is required.");

        try
        {
            var id = StandardId.Create(command.StandardId);
            if (await _repository.ExistsAsync(id, cancellationToken))
                return Fail(HostErrorCodes.AlreadyExists, $"Standard '{id.Value}' already exists.");

            var familyId = command.FamilyId is null ? null : StandardFamilyId.Create(command.FamilyId);
            if (familyId is not null && !await _families.ExistsAsync(familyId, cancellationToken))
                return Fail(HostErrorCodes.NotFound, $"Standard family '{familyId.Value}' was not found.");

            var entity = Standard.Create(
                id,
                command.Name,
                familyId,
                command.Description,
                command.RuleSetRef,
                command.Status,
                command.ProvidedCapabilities,
                command.SourcePriority,
                command.StandardCode);

            await _repository.AddAsync(entity, cancellationToken);
            await _unitOfWork.SaveChangesAsync(cancellationToken);
            return Result<StandardDto>.Ok(ToDto(entity));
        }
        catch (DomainException ex)
        {
            return FromDomainException(ex);
        }
    }

    /// <summary>更新标准基本信息与能力集合。</summary>
    public async Task<Result<StandardDto>> UpdateAsync(
        UpdateStandardCommand command,
        CancellationToken cancellationToken = default)
    {
        if (command is null)
            return Fail(HostErrorCodes.InvalidRequest, "Update command is required.");

        return await ExecuteAsync(
            command.StandardId,
            async (entity, ct) =>
            {
                var familyId = command.FamilyId is null ? null : StandardFamilyId.Create(command.FamilyId);
                if (familyId is not null && !await _families.ExistsAsync(familyId, ct))
                {
                    return new ApplicationError(
                        HostErrorCodes.NotFound,
                        $"Standard family '{familyId.Value}' was not found.");
                }

                entity.UpdateBasicInfo(
                    command.Name,
                    familyId,
                    command.Description,
                    command.RuleSetRef,
                    command.ProvidedCapabilities,
                    command.SourcePriority,
                    command.StandardCode);
                return null;
            },
            cancellationToken);
    }

    /// <summary>变更标准状态。</summary>
    public Task<Result<StandardDto>> ChangeStatusAsync(
        string standardId,
        ScopeStatus status,
        CancellationToken cancellationToken = default)
        => ExecuteAsync(
            standardId,
            (entity, _) =>
            {
                entity.ChangeStatus(status);
                return Task.FromResult<ApplicationError?>(null);
            },
            cancellationToken);

    /// <summary>查询标准。</summary>
    public async Task<Result<StandardDto>> GetAsync(
        string standardId,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var id = StandardId.Create(standardId);
            var entity = await _repository.GetByIdAsync(id, cancellationToken);
            return entity is null
                ? Fail(HostErrorCodes.NotFound, $"Standard '{id.Value}' was not found.")
                : Result<StandardDto>.Ok(ToDto(entity));
        }
        catch (DomainException ex)
        {
            return FromDomainException(ex);
        }
    }

    /// <summary>新增或更新标准参数贡献声明，要求引用参数存在且为 Active。</summary>
    public async Task<Result<StandardDto>> SetContributionAsync(
        SetStandardContributionCommand command,
        CancellationToken cancellationToken = default)
    {
        if (command is null)
            return Fail(HostErrorCodes.InvalidRequest, "Set contribution command is required.");

        var paramError = await ParameterReferenceValidation.ValidateActiveParameterAsync(
            _paramDefinitions,
            command.ParamName,
            cancellationToken);
        if (paramError is not null)
            return Result<StandardDto>.Fail(paramError);

        return await ExecuteAsync(
            command.StandardId,
            (entity, _) =>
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

    /// <summary>移除标准参数贡献声明。</summary>
    public async Task<Result<StandardDto>> RemoveContributionAsync(
        string standardId,
        string paramName,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var id = StandardId.Create(standardId);
            var entity = await _repository.GetByIdAsync(id, cancellationToken);
            if (entity is null)
                return Fail(HostErrorCodes.NotFound, $"Standard '{id.Value}' was not found.");

            if (!entity.RemoveContribution(paramName))
            {
                return Fail(
                    HostErrorCodes.NotFound,
                    $"Contribution '{paramName}' was not found in standard '{id.Value}'.");
            }

            _repository.Update(entity);
            await _unitOfWork.SaveChangesAsync(cancellationToken);
            return Result<StandardDto>.Ok(ToDto(entity));
        }
        catch (DomainException ex)
        {
            return FromDomainException(ex);
        }
    }

    /// <summary>统一读取 → 变更 → 保存流程。</summary>
    private async Task<Result<StandardDto>> ExecuteAsync(
        string standardId,
        Func<Standard, CancellationToken, Task<ApplicationError?>> action,
        CancellationToken cancellationToken)
    {
        try
        {
            var id = StandardId.Create(standardId);
            var entity = await _repository.GetByIdAsync(id, cancellationToken);
            if (entity is null)
                return Fail(HostErrorCodes.NotFound, $"Standard '{id.Value}' was not found.");

            var error = await action(entity, cancellationToken);
            if (error is not null)
                return Result<StandardDto>.Fail(error);

            _repository.Update(entity);
            await _unitOfWork.SaveChangesAsync(cancellationToken);
            return Result<StandardDto>.Ok(ToDto(entity));
        }
        catch (DomainException ex)
        {
            return FromDomainException(ex);
        }
    }

    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<StandardDto>>> ListAsync(
        CancellationToken cancellationToken = default)
    {
        var entities = await _repository.ListAsync(cancellationToken);
        return Result<IReadOnlyList<StandardDto>>.Ok(
            entities.Select(ToDto).ToArray());
    }

    private static StandardDto ToDto(Standard entity)
        => new(
            entity.Id.Value,
            entity.Code.Value,
            entity.Name,
            entity.Description,
            entity.FamilyId?.Value,
            entity.RuleSetRef,
            entity.Status,
            entity.ProvidedCapabilities.ToArray(),
            entity.ProvidedParameters.Select(ToContributionDto).ToArray(),
            entity.CreatedAtUtc,
            entity.UpdatedAtUtc,
            entity.SourcePriority);

    private static StandardParameterContributionDto ToContributionDto(StandardParameterContribution contribution)
        => new(
            contribution.ParamName,
            contribution.IsDefaultProducer,
            contribution.Priority,
            contribution.RequiredInputs.ToArray(),
            contribution.IsSealed,
            contribution.IsEligibleAsCondition);

    private static Result<StandardDto> Fail(string code, string message)
        => Result<StandardDto>.Fail(code, message);

    private static Result<StandardDto> FromDomainException(DomainException exception)
        => Result<StandardDto>.Fail(
            HostErrorCodes.DomainRuleViolation,
            exception.Message,
            exception.Code is null ? null : new[] { exception.Code });
}
