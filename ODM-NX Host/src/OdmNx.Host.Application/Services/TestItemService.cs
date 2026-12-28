using OdmNx.Host.Application.Contracts;
using OdmNx.Host.Application.Interfaces;
using OdmNx.Host.Domain.Aggregates.TestItems;
using OdmNx.Host.Domain.Enums;
using OdmNx.Host.Domain.Primitives;
using OdmNx.Host.Domain.ValueObjects;

namespace OdmNx.Host.Application.Services;

/// <summary>
/// 测试项与需求契约应用服务：管理 TestItem 基本信息、需求组与参数需求。
/// 写入需求前校验引用的 <c>ParamDefinition</c> 存在且为 Active。
/// </summary>
public sealed class TestItemService : ITestItemService
{
    private readonly ITestItemRepository _repository;
    private readonly IParamDefinitionRepository _paramDefinitions;
    private readonly IUnitOfWork _unitOfWork;

    /// <summary>注入测试项仓储、参数定义仓储与工作单元。</summary>
    public TestItemService(
        ITestItemRepository repository,
        IParamDefinitionRepository paramDefinitions,
        IUnitOfWork unitOfWork)
    {
        _repository = repository ?? throw new ArgumentNullException(nameof(repository));
        _paramDefinitions = paramDefinitions ?? throw new ArgumentNullException(nameof(paramDefinitions));
        _unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
    }

    /// <summary>
    /// 创建测试项；标识重复或字段不合法时返回失败结果。
    /// </summary>
    public async Task<Result<TestItemDto>> CreateAsync(
        CreateTestItemCommand command,
        CancellationToken cancellationToken = default)
    {
        if (command is null)
            return Fail(HostErrorCodes.InvalidRequest, "Create command is required.");

        try
        {
            var id = TestItemId.Create(command.TestItemId);
            if (await _repository.ExistsAsync(id, cancellationToken))
                return Fail(HostErrorCodes.AlreadyExists, $"Test item '{id.Value}' already exists.");

            var entity = TestItem.Create(
                id,
                command.NameEn,
                command.NameChn,
                command.Description,
                command.Group,
                command.IsFeasible,
                command.Status);

            await _repository.AddAsync(entity, cancellationToken);
            await _unitOfWork.SaveChangesAsync(cancellationToken);
            return Result<TestItemDto>.Ok(ToDto(entity));
        }
        catch (DomainException ex)
        {
            return FromDomainException(ex);
        }
    }

    /// <summary>
    /// 更新测试项基本信息。
    /// </summary>
    public async Task<Result<TestItemDto>> UpdateAsync(
        UpdateTestItemCommand command,
        CancellationToken cancellationToken = default)
    {
        if (command is null)
            return Fail(HostErrorCodes.InvalidRequest, "Update command is required.");

        return await ExecuteOnItemAsync(
            command.TestItemId,
            item => item.UpdateBasicInfo(
                command.NameEn,
                command.NameChn,
                command.Description,
                command.Group,
                command.IsFeasible),
            cancellationToken);
    }

    /// <summary>
    /// 变更测试项状态。
    /// </summary>
    public async Task<Result<TestItemDto>> ChangeStatusAsync(
        string testItemId,
        TestItemStatus status,
        CancellationToken cancellationToken = default)
        => await ExecuteOnItemAsync(testItemId, item => item.ChangeStatus(status), cancellationToken);

    /// <summary>
    /// 查询测试项及需求组。
    /// </summary>
    public async Task<Result<TestItemDto>> GetAsync(
        string testItemId,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var id = TestItemId.Create(testItemId);
            var entity = await _repository.GetByIdAsync(id, cancellationToken);
            return entity is null
                ? Fail(HostErrorCodes.NotFound, $"Test item '{id.Value}' was not found.")
                : Result<TestItemDto>.Ok(ToDto(entity));
        }
        catch (DomainException ex)
        {
            return FromDomainException(ex);
        }
    }

    /// <summary>
    /// 添加需求组。
    /// </summary>
    public async Task<Result<TestItemDto>> AddRequirementGroupAsync(
        AddRequirementGroupCommand command,
        CancellationToken cancellationToken = default)
    {
        if (command is null)
            return Fail(HostErrorCodes.InvalidRequest, "Add group command is required.");

        return await ExecuteOnItemAsync(
            command.TestItemId,
            item => item.AddRequirementGroup(
                command.GroupKey,
                command.DisplayName,
                command.Role,
                command.ActivationConditionJson,
                command.RequiredCapabilities),
            cancellationToken);
    }

    /// <summary>
    /// 更新需求组元数据。
    /// </summary>
    public async Task<Result<TestItemDto>> UpdateRequirementGroupAsync(
        UpdateRequirementGroupCommand command,
        CancellationToken cancellationToken = default)
    {
        if (command is null)
            return Fail(HostErrorCodes.InvalidRequest, "Update group command is required.");

        return await ExecuteOnItemAsync(
            command.TestItemId,
            item => item.UpdateRequirementGroup(
                command.GroupKey,
                command.DisplayName,
                command.Role,
                command.ActivationConditionJson,
                command.RequiredCapabilities),
            cancellationToken);
    }

    /// <summary>
    /// 移除需求组；组不存在返回 NotFound。
    /// </summary>
    public async Task<Result<TestItemDto>> RemoveRequirementGroupAsync(
        string testItemId,
        string groupKey,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var id = TestItemId.Create(testItemId);
            var entity = await _repository.GetByIdAsync(id, cancellationToken);
            if (entity is null)
                return Fail(HostErrorCodes.NotFound, $"Test item '{id.Value}' was not found.");

            if (!entity.RemoveRequirementGroup(groupKey))
            {
                return Fail(
                    HostErrorCodes.NotFound,
                    $"Requirement group '{groupKey}' was not found in test item '{id.Value}'.");
            }

            _repository.Update(entity);
            await _unitOfWork.SaveChangesAsync(cancellationToken);
            return Result<TestItemDto>.Ok(ToDto(entity));
        }
        catch (DomainException ex)
        {
            return FromDomainException(ex);
        }
    }

    /// <summary>
    /// 在需求组内新增或更新参数需求；要求引用参数存在于全局参数目录且为 Active。
    /// </summary>
    public async Task<Result<TestItemDto>> SetRequirementAsync(
        SetTestItemRequirementCommand command,
        CancellationToken cancellationToken = default)
    {
        if (command is null)
            return Fail(HostErrorCodes.InvalidRequest, "Set requirement command is required.");

        try
        {
            var id = TestItemId.Create(command.TestItemId);
            var paramReferenceError = await ValidateParameterReferenceAsync(command.ParamName, cancellationToken);
            if (paramReferenceError is not null)
                return Result<TestItemDto>.Fail(paramReferenceError);

            var entity = await _repository.GetByIdAsync(id, cancellationToken);
            if (entity is null)
                return Fail(HostErrorCodes.NotFound, $"Test item '{id.Value}' was not found.");

            var group = entity.GetRequirementGroup(command.GroupKey);
            entity.SetRequirement(
                group.GroupKey,
                command.ParamName,
                command.IsRequired,
                command.MissingPolicy,
                command.DefaultValue,
                command.SourcePreference,
                command.IsSealed,
                command.SourcePrecedence,
                command.IsEligibleAsCondition);

            _repository.Update(entity);
            await _unitOfWork.SaveChangesAsync(cancellationToken);
            return Result<TestItemDto>.Ok(ToDto(entity));
        }
        catch (DomainException ex)
        {
            return FromDomainException(ex);
        }
    }

    /// <summary>
    /// 移除需求组内参数需求。
    /// </summary>
    public async Task<Result<TestItemDto>> RemoveRequirementAsync(
        string testItemId,
        string groupKey,
        string paramName,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var id = TestItemId.Create(testItemId);
            var entity = await _repository.GetByIdAsync(id, cancellationToken);
            if (entity is null)
                return Fail(HostErrorCodes.NotFound, $"Test item '{id.Value}' was not found.");

            var group = entity.FindRequirementGroup(groupKey);
            if (group is null)
            {
                return Fail(
                    HostErrorCodes.NotFound,
                    $"Requirement group '{groupKey}' was not found in test item '{id.Value}'.");
            }

            if (!entity.RemoveRequirement(group.GroupKey, paramName))
            {
                return Fail(
                    HostErrorCodes.NotFound,
                    $"Requirement '{paramName}' was not found in group '{groupKey}'.");
            }

            _repository.Update(entity);
            await _unitOfWork.SaveChangesAsync(cancellationToken);
            return Result<TestItemDto>.Ok(ToDto(entity));
        }
        catch (DomainException ex)
        {
            return FromDomainException(ex);
        }
    }

    /// <summary>
    /// 统一的读取测试项 → 执行变更 → 保存流程。
    /// </summary>
    private async Task<Result<TestItemDto>> ExecuteOnItemAsync(
        string testItemId,
        Action<TestItem> action,
        CancellationToken cancellationToken)
    {
        try
        {
            var id = TestItemId.Create(testItemId);
            var entity = await _repository.GetByIdAsync(id, cancellationToken);
            if (entity is null)
                return Fail(HostErrorCodes.NotFound, $"Test item '{id.Value}' was not found.");

            action(entity);
            _repository.Update(entity);
            await _unitOfWork.SaveChangesAsync(cancellationToken);
            return Result<TestItemDto>.Ok(ToDto(entity));
        }
        catch (DomainException ex)
        {
            return FromDomainException(ex);
        }
    }

    /// <summary>
    /// 校验需求引用的全局参数定义存在且处于 Active 状态。
    /// </summary>
    private async Task<ApplicationError?> ValidateParameterReferenceAsync(
        string paramName,
        CancellationToken cancellationToken)
    {
        var normalized = TestItemParameterRequirement.NormalizeParamName(paramName);
        var definition = await _paramDefinitions.GetByNameAsync(normalized, cancellationToken);
        if (definition is null)
        {
            return new ApplicationError(
                HostErrorCodes.NotFound,
                $"Parameter definition '{normalized}' was not found.");
        }

        if (!definition.IsActive)
        {
            return new ApplicationError(
                HostErrorCodes.DomainRuleViolation,
                $"Parameter definition '{normalized}' is not active (status: {definition.Status}).");
        }

        return null;
    }

    /// <summary>API 友好的 DTO 映射。</summary>
    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<TestItemDto>>> ListAsync(
        CancellationToken cancellationToken = default)
    {
        var entities = await _repository.ListAsync(cancellationToken);
        return Result<IReadOnlyList<TestItemDto>>.Ok(
            entities.Select(ToDto).ToArray());
    }

    private static TestItemDto ToDto(TestItem entity)
        => new(
            entity.Id.Value,
            entity.NameEn,
            entity.NameChn,
            entity.Description,
            entity.Group,
            entity.IsFeasible,
            entity.Status,
            entity.RequirementGroups.Select(group => new RequirementGroupDto(
                group.GroupKey,
                group.DisplayName,
                group.Role,
                group.ActivationConditionJson,
                group.Requirements.Select(requirement => new TestItemParameterRequirementDto(
                    requirement.ParamName,
                    requirement.IsRequired,
                    requirement.MissingPolicy,
                    requirement.DefaultValue,
                    requirement.SourcePreference,
                    requirement.IsSealed,
                    requirement.SourcePrecedence.ToArray(),
                    requirement.IsEligibleAsCondition)).ToArray(),
                group.RequiredCapabilities.ToArray())).ToArray(),
            entity.CreatedAtUtc,
            entity.UpdatedAtUtc);

    /// <summary>构造失败结果。</summary>
    private static Result<TestItemDto> Fail(string code, string message, IReadOnlyList<string>? details = null)
        => Result<TestItemDto>.Fail(code, message, details);

    /// <summary>把领域异常映射为应用层结果。</summary>
    private static Result<TestItemDto> FromDomainException(DomainException exception)
        => Result<TestItemDto>.Fail(
            HostErrorCodes.DomainRuleViolation,
            exception.Message,
            exception.Code is null ? null : new[] { exception.Code });
}
