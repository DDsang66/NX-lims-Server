using OdmNx.Host.Application.Contracts;
using OdmNx.Host.Application.Interfaces;
using OdmNx.Host.Domain.Aggregates.ParamDefinitions;
using OdmNx.Host.Domain.Primitives;
using OdmNx.Host.Domain.ValueObjects;

namespace OdmNx.Host.Application.Services;

/// <summary>
/// 参数定义目录应用服务：封装参数总表的创建、更新、启用、废弃与查询用例。
/// </summary>
public sealed class ParamDefinitionService : IParamDefinitionService
{
    private readonly IParamDefinitionRepository _repository;
    private readonly IUnitOfWork _unitOfWork;

    /// <summary>注入参数定义仓储与工作单元。</summary>
    public ParamDefinitionService(
        IParamDefinitionRepository repository,
        IUnitOfWork unitOfWork)
    {
        _repository = repository ?? throw new ArgumentNullException(nameof(repository));
        _unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
    }

    /// <summary>
    /// 创建参数定义；参数名非法、重复或字段不满足不变式时返回失败结果。
    /// </summary>
    public async Task<Result<ParamDefinitionDto>> CreateAsync(
        CreateParamDefinitionCommand command,
        CancellationToken cancellationToken = default)
    {
        if (command is null)
            return Result<ParamDefinitionDto>.Fail(HostErrorCodes.InvalidRequest, "Create command is required.");

        try
        {
            var id = ParamDefinitionId.Create(command.ParamName);
            if (await _repository.ExistsByNameAsync(id.Value, cancellationToken))
            {
                return Result<ParamDefinitionDto>.Fail(
                    HostErrorCodes.AlreadyExists,
                    $"Parameter definition '{id.Value}' already exists.");
            }

            var entity = ParamDefinition.Create(
                id,
                command.ValueType,
                command.DisplayName,
                command.Description,
                command.Unit,
                command.Precision,
                command.AllowedValues);

            await _repository.AddAsync(entity, cancellationToken);
            await _unitOfWork.SaveChangesAsync(cancellationToken);
            return Result<ParamDefinitionDto>.Ok(ToDto(entity));
        }
        catch (DomainException ex)
        {
            return FromDomainException(ex);
        }
    }

    /// <summary>
    /// 更新参数定义元数据；找不到返回 NotFound，已废弃或字段非法返回领域规则冲突。
    /// </summary>
    public async Task<Result<ParamDefinitionDto>> UpdateAsync(
        string paramName,
        UpdateParamDefinitionCommand command,
        CancellationToken cancellationToken = default)
    {
        if (command is null)
            return Result<ParamDefinitionDto>.Fail(HostErrorCodes.InvalidRequest, "Update command is required.");

        try
        {
            var id = ParamDefinitionId.Create(paramName);
            var entity = await _repository.GetByNameAsync(id.Value, cancellationToken);
            if (entity is null)
            {
                return Result<ParamDefinitionDto>.Fail(
                    HostErrorCodes.NotFound,
                    $"Parameter definition '{id.Value}' was not found.");
            }

            entity.UpdateDetails(
                command.ValueType,
                command.DisplayName,
                command.Description,
                command.Unit,
                command.Precision,
                command.AllowedValues);

            await _unitOfWork.SaveChangesAsync(cancellationToken);
            return Result<ParamDefinitionDto>.Ok(ToDto(entity));
        }
        catch (DomainException ex)
        {
            return FromDomainException(ex);
        }
    }

    /// <summary>
    /// 启用参数定义。
    /// </summary>
    public Task<Result<ParamDefinitionDto>> ActivateAsync(
        string paramName,
        CancellationToken cancellationToken = default)
        => TransitionAsync(paramName, entity => entity.Activate(), cancellationToken);

    /// <summary>
    /// 废弃参数定义。
    /// </summary>
    public Task<Result<ParamDefinitionDto>> DeprecateAsync(
        string paramName,
        CancellationToken cancellationToken = default)
        => TransitionAsync(paramName, entity => entity.Deprecate(), cancellationToken);

    /// <summary>
    /// 按参数名读取参数定义并返回 DTO。
    /// </summary>
    public async Task<Result<ParamDefinitionDto>> GetAsync(
        string paramName,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var id = ParamDefinitionId.Create(paramName);
            var entity = await _repository.GetByNameAsync(id.Value, cancellationToken);
            return entity is null
                ? Result<ParamDefinitionDto>.Fail(
                    HostErrorCodes.NotFound,
                    $"Parameter definition '{id.Value}' was not found.")
                : Result<ParamDefinitionDto>.Ok(ToDto(entity));
        }
        catch (DomainException ex)
        {
            return FromDomainException(ex);
        }
    }

    /// <summary>
    /// 执行统一的读取 → 状态变更 → 保存流程。
    /// </summary>
    private async Task<Result<ParamDefinitionDto>> TransitionAsync(
        string paramName,
        Action<ParamDefinition> transition,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(transition);

        try
        {
            var id = ParamDefinitionId.Create(paramName);
            var entity = await _repository.GetByNameAsync(id.Value, cancellationToken);
            if (entity is null)
            {
                return Result<ParamDefinitionDto>.Fail(
                    HostErrorCodes.NotFound,
                    $"Parameter definition '{id.Value}' was not found.");
            }

            transition(entity);
            await _unitOfWork.SaveChangesAsync(cancellationToken);
            return Result<ParamDefinitionDto>.Ok(ToDto(entity));
        }
        catch (DomainException ex)
        {
            return FromDomainException(ex);
        }
    }

    /// <summary>
    /// 把领域聚合映射为对外 DTO。
    /// </summary>
    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<ParamDefinitionDto>>> ListAsync(
        CancellationToken cancellationToken = default)
    {
        var entities = await _repository.ListAsync(cancellationToken);
        return Result<IReadOnlyList<ParamDefinitionDto>>.Ok(
            entities.Select(ToDto).ToArray());
    }

    private static ParamDefinitionDto ToDto(ParamDefinition entity)
        => new(
            entity.ParamName,
            entity.ValueType,
            entity.Unit,
            entity.Precision,
            entity.DisplayName,
            entity.Description,
            entity.AllowedValues.ToArray(),
            entity.Status,
            entity.CreatedAtUtc,
            entity.UpdatedAtUtc);

    /// <summary>
    /// 把领域异常映射为应用层失败结果。
    /// </summary>
    private static Result<ParamDefinitionDto> FromDomainException(DomainException exception)
        => Result<ParamDefinitionDto>.Fail(
            HostErrorCodes.DomainRuleViolation,
            exception.Message,
            exception.Code is null ? null : new[] { exception.Code });
}
