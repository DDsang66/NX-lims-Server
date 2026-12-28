using OdmNx.Host.Application.Contracts;
using OdmNx.Host.Application.Interfaces;
using OdmNx.Host.Domain.Aggregates.Bindings;
using OdmNx.Host.Domain.Enums;
using OdmNx.Host.Domain.Primitives;
using OdmNx.Host.Domain.ValueObjects;

namespace OdmNx.Host.Application.Services;

/// <summary>
/// 测试项-标准/标准族绑定应用服务：管理绑定目标、补充规则集引用、生产者偏好、
/// 生效状态与额外参数需求（校验目标与参数定义）。
/// </summary>
public sealed class TestItemStandardBindingService : ITestItemStandardBindingService
{
    private readonly ITestItemStandardBindingRepository _repository;
    private readonly ITestItemRepository _testItems;
    private readonly IStandardRepository _standards;
    private readonly IStandardFamilyRepository _standardFamilies;
    private readonly IParamDefinitionRepository _paramDefinitions;
    private readonly IUnitOfWork _unitOfWork;

    /// <summary>注入绑定仓储、目标引用仓储、参数定义仓储与工作单元。</summary>
    public TestItemStandardBindingService(
        ITestItemStandardBindingRepository repository,
        ITestItemRepository testItems,
        IStandardRepository standards,
        IStandardFamilyRepository standardFamilies,
        IParamDefinitionRepository paramDefinitions,
        IUnitOfWork unitOfWork)
    {
        _repository = repository ?? throw new ArgumentNullException(nameof(repository));
        _testItems = testItems ?? throw new ArgumentNullException(nameof(testItems));
        _standards = standards ?? throw new ArgumentNullException(nameof(standards));
        _standardFamilies = standardFamilies ?? throw new ArgumentNullException(nameof(standardFamilies));
        _paramDefinitions = paramDefinitions ?? throw new ArgumentNullException(nameof(paramDefinitions));
        _unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
    }

    /// <summary>创建绑定并校验目标引用。</summary>
    public async Task<Result<TestItemStandardBindingDto>> CreateAsync(
        CreateTestItemStandardBindingCommand command,
        CancellationToken cancellationToken = default)
    {
        if (command is null)
            return Fail(HostErrorCodes.InvalidRequest, "Create command is required.");

        try
        {
            var testItemId = TestItemId.Create(command.TestItemId);
            var standardId = string.IsNullOrWhiteSpace(command.StandardId) ? null : StandardId.Create(command.StandardId);
            var familyId = string.IsNullOrWhiteSpace(command.StandardFamilyId) ? null : StandardFamilyId.Create(command.StandardFamilyId);

            var targetError = await ValidateTargetsAsync(testItemId, standardId, familyId, cancellationToken);
            if (targetError is not null)
                return Result<TestItemStandardBindingDto>.Fail(targetError);

            if (await _repository.ExistsAsync(testItemId, standardId, familyId, cancellationToken))
            {
                return Fail(
                    HostErrorCodes.AlreadyExists,
                    $"Binding for test item '{testItemId.Value}' already exists for the target standard/family.");
            }

            var entity = TestItemStandardBinding.Create(
                testItemId,
                standardId,
                familyId,
                command.SupplementRuleSetRef,
                command.ProducerPreference,
                command.Priority,
                command.Status,
                command.EffectiveDateUtc,
                ToDomainBindings(command.CapabilityBindings));

            await _repository.AddAsync(entity, cancellationToken);
            await _unitOfWork.SaveChangesAsync(cancellationToken);
            return Result<TestItemStandardBindingDto>.Ok(ToDto(entity));
        }
        catch (DomainException ex)
        {
            return FromDomainException(ex);
        }
    }

    /// <summary>更新绑定内容并校验目标引用。</summary>
    public async Task<Result<TestItemStandardBindingDto>> UpdateAsync(
        UpdateTestItemStandardBindingCommand command,
        CancellationToken cancellationToken = default)
    {
        if (command is null)
            return Fail(HostErrorCodes.InvalidRequest, "Update command is required.");

        try
        {
            var entity = await _repository.GetByIdAsync(command.Id, cancellationToken);
            if (entity is null)
                return Fail(HostErrorCodes.NotFound, $"Binding '{command.Id}' was not found.");

            var standardId = string.IsNullOrWhiteSpace(command.StandardId) ? null : StandardId.Create(command.StandardId);
            var familyId = string.IsNullOrWhiteSpace(command.StandardFamilyId) ? null : StandardFamilyId.Create(command.StandardFamilyId);

            var targetError = await ValidateTargetsAsync(entity.TestItemId, standardId, familyId, cancellationToken);
            if (targetError is not null)
                return Result<TestItemStandardBindingDto>.Fail(targetError);

            entity.Update(
                standardId,
                familyId,
                command.SupplementRuleSetRef,
                command.ProducerPreference,
                command.Priority,
                command.Status,
                command.EffectiveDateUtc,
                ToDomainBindings(command.CapabilityBindings));
            _repository.Update(entity);
            await _unitOfWork.SaveChangesAsync(cancellationToken);
            return Result<TestItemStandardBindingDto>.Ok(ToDto(entity));
        }
        catch (DomainException ex)
        {
            return FromDomainException(ex);
        }
    }

    /// <summary>变更绑定状态。</summary>
    public Task<Result<TestItemStandardBindingDto>> ChangeStatusAsync(
        Guid id,
        ScopeStatus status,
        CancellationToken cancellationToken = default)
        => ExecuteAsync(
            id,
            entity => entity.ChangeStatus(status),
            cancellationToken);

    /// <summary>查询绑定。</summary>
    public async Task<Result<TestItemStandardBindingDto>> GetAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var entity = await _repository.GetByIdAsync(id, cancellationToken);
        return entity is null
            ? Fail(HostErrorCodes.NotFound, $"Binding '{id}' was not found.")
            : Result<TestItemStandardBindingDto>.Ok(ToDto(entity));
    }

    /// <summary>新增或更新额外参数需求，要求引用参数定义存在且 Active。</summary>
    public async Task<Result<TestItemStandardBindingDto>> SetRequirementAsync(
        SetBindingRequirementCommand command,
        CancellationToken cancellationToken = default)
    {
        if (command is null)
            return Fail(HostErrorCodes.InvalidRequest, "Set requirement command is required.");

        var paramError = await ParameterReferenceValidation.ValidateActiveParameterAsync(
            _paramDefinitions,
            command.ParamName,
            cancellationToken);
        if (paramError is not null)
            return Result<TestItemStandardBindingDto>.Fail(paramError);

        return await ExecuteAsync(
            command.BindingId,
            entity => entity.SetRequirement(
                command.ParamName,
                command.IsRequired,
                command.MissingPolicy,
                command.DefaultValue,
                command.SourcePreference,
                command.IsSealed,
                command.SourcePrecedence,
                command.IsEligibleAsCondition),
            cancellationToken);
    }

    /// <summary>移除额外参数需求。</summary>
    public async Task<Result<TestItemStandardBindingDto>> RemoveRequirementAsync(
        Guid bindingId,
        string paramName,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var entity = await _repository.GetByIdAsync(bindingId, cancellationToken);
            if (entity is null)
                return Fail(HostErrorCodes.NotFound, $"Binding '{bindingId}' was not found.");

            if (!entity.RemoveRequirement(paramName))
            {
                return Fail(
                    HostErrorCodes.NotFound,
                    $"Requirement '{paramName}' was not found in binding '{bindingId}'.");
            }

            _repository.Update(entity);
            await _unitOfWork.SaveChangesAsync(cancellationToken);
            return Result<TestItemStandardBindingDto>.Ok(ToDto(entity));
        }
        catch (DomainException ex)
        {
            return FromDomainException(ex);
        }
    }

    private async Task<Result<TestItemStandardBindingDto>> ExecuteAsync(
        Guid id,
        Action<TestItemStandardBinding> action,
        CancellationToken cancellationToken)
    {
        try
        {
            var entity = await _repository.GetByIdAsync(id, cancellationToken);
            if (entity is null)
                return Fail(HostErrorCodes.NotFound, $"Binding '{id}' was not found.");

            action(entity);
            _repository.Update(entity);
            await _unitOfWork.SaveChangesAsync(cancellationToken);
            return Result<TestItemStandardBindingDto>.Ok(ToDto(entity));
        }
        catch (DomainException ex)
        {
            return FromDomainException(ex);
        }
    }

    private async Task<ApplicationError?> ValidateTargetsAsync(
        TestItemId testItemId,
        StandardId? standardId,
        StandardFamilyId? standardFamilyId,
        CancellationToken cancellationToken)
    {
        if (!await _testItems.ExistsAsync(testItemId, cancellationToken))
        {
            return new ApplicationError(
                HostErrorCodes.NotFound,
                $"Test item '{testItemId.Value}' was not found.");
        }

        if (standardId is not null && !await _standards.ExistsAsync(standardId, cancellationToken))
        {
            return new ApplicationError(
                HostErrorCodes.NotFound,
                $"Standard '{standardId.Value}' was not found.");
        }

        if (standardFamilyId is not null && !await _standardFamilies.ExistsAsync(standardFamilyId, cancellationToken))
        {
            return new ApplicationError(
                HostErrorCodes.NotFound,
                $"Standard family '{standardFamilyId.Value}' was not found.");
        }

        return null;
    }

    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<TestItemStandardBindingDto>>> ListByTestItemAsync(
        string testItemId,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var id = TestItemId.Create(testItemId);
            var entities = await _repository.ListByTestItemAsync(id, cancellationToken);
            return Result<IReadOnlyList<TestItemStandardBindingDto>>.Ok(
                entities.Select(ToDto).ToArray());
        }
        catch (DomainException ex)
        {
            return Result<IReadOnlyList<TestItemStandardBindingDto>>.Fail(
                HostErrorCodes.DomainRuleViolation,
                ex.Message,
                ex.Code is null ? null : new[] { ex.Code });
        }
    }

    private static TestItemStandardBindingDto ToDto(TestItemStandardBinding entity)
        => new(
            entity.Id,
            entity.TestItemId.Value,
            entity.StandardId?.Value,
            entity.StandardFamilyId?.Value,
            entity.SupplementRuleSetRef,
            entity.ProducerPreference,
            entity.Priority,
            entity.Status,
            entity.EffectiveDateUtc,
            entity.ExtraParameterRequirements.Select(requirement => new TestItemParameterRequirementDto(
                requirement.ParamName,
                requirement.IsRequired,
                requirement.MissingPolicy,
                requirement.DefaultValue,
                requirement.SourcePreference,
                requirement.IsSealed,
                requirement.SourcePrecedence.ToArray(),
                requirement.IsEligibleAsCondition)).ToArray(),
            entity.CreatedAtUtc,
            entity.UpdatedAtUtc,
            entity.CapabilityBindings.Select(binding => new CapabilityBindingDto(
                binding.Capability,
                binding.ProviderReference)).ToArray());

    private static IReadOnlyList<CapabilityProviderBinding>? ToDomainBindings(
        IReadOnlyList<CapabilityBindingDto>? bindings)
        => bindings?.Select(binding => new CapabilityProviderBinding(
                binding.Capability,
                binding.ProviderReference))
            .ToArray();

    private static Result<TestItemStandardBindingDto> Fail(string code, string message)
        => Result<TestItemStandardBindingDto>.Fail(code, message);

    private static Result<TestItemStandardBindingDto> FromDomainException(DomainException exception)
        => Result<TestItemStandardBindingDto>.Fail(
            HostErrorCodes.DomainRuleViolation,
            exception.Message,
            exception.Code is null ? null : new[] { exception.Code });
}
