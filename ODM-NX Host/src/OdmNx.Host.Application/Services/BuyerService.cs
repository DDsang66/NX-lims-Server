using OdmNx.Host.Application.Contracts;
using OdmNx.Host.Application.Interfaces;
using OdmNx.Host.Domain.Aggregates.Buyers;
using OdmNx.Host.Domain.Enums;
using OdmNx.Host.Domain.Primitives;
using OdmNx.Host.Domain.ValueObjects;

namespace OdmNx.Host.Application.Services;

/// <summary>
/// 买家应用服务：管理 Buyer 基本信息、套餐/套餐行与买家 manual 策略引用。
/// </summary>
public sealed class BuyerService : IBuyerService
{
    private readonly IBuyerRepository _repository;
    private readonly IParamDefinitionRepository _paramDefinitions;
    private readonly ITestItemRepository _testItems;
    private readonly IStandardRepository _standards;
    private readonly IStandardFamilyRepository _standardFamilies;
    private readonly IUnitOfWork _unitOfWork;

    /// <summary>注入买家仓储、目标引用仓储、参数定义仓储与工作单元。</summary>
    public BuyerService(
        IBuyerRepository repository,
        IParamDefinitionRepository paramDefinitions,
        ITestItemRepository testItems,
        IStandardRepository standards,
        IStandardFamilyRepository standardFamilies,
        IUnitOfWork unitOfWork)
    {
        _repository = repository ?? throw new ArgumentNullException(nameof(repository));
        _paramDefinitions = paramDefinitions ?? throw new ArgumentNullException(nameof(paramDefinitions));
        _testItems = testItems ?? throw new ArgumentNullException(nameof(testItems));
        _standards = standards ?? throw new ArgumentNullException(nameof(standards));
        _standardFamilies = standardFamilies ?? throw new ArgumentNullException(nameof(standardFamilies));
        _unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
    }

    /// <summary>创建买家。</summary>
    public async Task<Result<BuyerDto>> CreateAsync(
        CreateBuyerCommand command,
        CancellationToken cancellationToken = default)
    {
        if (command is null)
            return Fail(HostErrorCodes.InvalidRequest, "Create command is required.");

        try
        {
            var id = BuyerId.Create(command.BuyerId);
            if (await _repository.ExistsAsync(id, cancellationToken))
                return Fail(HostErrorCodes.AlreadyExists, $"Buyer '{id.Value}' already exists.");

            var entity = Buyer.Create(
                id,
                command.Name,
                command.Description,
                command.Status,
                command.DefaultPackageSelectionPolicy);

            await _repository.AddAsync(entity, cancellationToken);
            await _unitOfWork.SaveChangesAsync(cancellationToken);
            return Result<BuyerDto>.Ok(ToDto(entity));
        }
        catch (DomainException ex)
        {
            return FromDomainException(ex);
        }
    }

    /// <summary>更新买家基本信息与默认套餐选择策略。</summary>
    public Task<Result<BuyerDto>> UpdateAsync(
        UpdateBuyerCommand command,
        CancellationToken cancellationToken = default)
    {
        if (command is null)
            return Task.FromResult(Fail(HostErrorCodes.InvalidRequest, "Update command is required."));

        return ExecuteAsync(
            command.BuyerId,
            buyer => buyer.UpdateBasicInfo(command.Name, command.Description, command.DefaultPackageSelectionPolicy),
            cancellationToken);
    }

    /// <summary>变更买家状态。</summary>
    public Task<Result<BuyerDto>> ChangeStatusAsync(
        string buyerId,
        ScopeStatus status,
        CancellationToken cancellationToken = default)
        => ExecuteAsync(buyerId, buyer => buyer.ChangeStatus(status), cancellationToken);

    /// <summary>查询买家。</summary>
    public async Task<Result<BuyerDto>> GetAsync(
        string buyerId,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var id = BuyerId.Create(buyerId);
            var entity = await _repository.GetByIdAsync(id, cancellationToken);
            return entity is null
                ? Fail(HostErrorCodes.NotFound, $"Buyer '{id.Value}' was not found.")
                : Result<BuyerDto>.Ok(ToDto(entity));
        }
        catch (DomainException ex)
        {
            return FromDomainException(ex);
        }
    }

    /// <summary>添加套餐。</summary>
    public Task<Result<BuyerDto>> AddPackageAsync(
        AddBuyerPackageCommand command,
        CancellationToken cancellationToken = default)
    {
        if (command is null)
            return Task.FromResult(Fail(HostErrorCodes.InvalidRequest, "Add package command is required."));

        return ExecuteAsync(
            command.BuyerId,
            buyer => buyer.AddPackage(
                BuyerPackageId.Create(command.PackageId),
                command.MenuName,
                command.PackageCode,
                command.Version,
                command.Status),
            cancellationToken);
    }

    /// <summary>更新套餐基本信息。</summary>
    public Task<Result<BuyerDto>> UpdatePackageAsync(
        UpdateBuyerPackageCommand command,
        CancellationToken cancellationToken = default)
    {
        if (command is null)
            return Task.FromResult(Fail(HostErrorCodes.InvalidRequest, "Update package command is required."));

        return ExecuteAsync(
            command.BuyerId,
            buyer => buyer.UpdatePackage(
                BuyerPackageId.Create(command.PackageId),
                command.MenuName,
                command.PackageCode,
                command.Version,
                command.Status),
            cancellationToken);
    }

    /// <summary>移除套餐。</summary>
    public async Task<Result<BuyerDto>> RemovePackageAsync(
        string buyerId,
        string packageId,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var id = BuyerId.Create(buyerId);
            var buyer = await _repository.GetByIdAsync(id, cancellationToken);
            if (buyer is null)
                return Fail(HostErrorCodes.NotFound, $"Buyer '{id.Value}' was not found.");

            var packageKey = BuyerPackageId.Create(packageId);
            if (!buyer.RemovePackage(packageKey))
            {
                return Fail(
                    HostErrorCodes.NotFound,
                    $"Package '{packageKey.Value}' was not found in buyer '{id.Value}'.");
            }

            _repository.Update(buyer);
            await _unitOfWork.SaveChangesAsync(cancellationToken);
            return Result<BuyerDto>.Ok(ToDto(buyer));
        }
        catch (DomainException ex)
        {
            return FromDomainException(ex);
        }
    }

    /// <summary>添加套餐行并校验目标引用存在。</summary>
    public async Task<Result<BuyerDto>> AddPackageLineAsync(
        AddPackageLineCommand command,
        CancellationToken cancellationToken = default)
    {
        if (command is null)
            return Fail(HostErrorCodes.InvalidRequest, "Add package line command is required.");

        var targets = ParseLineTargets(command.TestItemId, command.StandardFamilyId, command.StandardId);
        if (targets.Error is not null)
            return Result<BuyerDto>.Fail(targets.Error);

        var targetError = await ValidateLineTargetsAsync(targets, cancellationToken);
        if (targetError is not null)
            return Result<BuyerDto>.Fail(targetError);

        return await ExecuteAsync(
            command.BuyerId,
            buyer => buyer.AddPackageLine(
                BuyerPackageId.Create(command.PackageId),
                BuyerPackageLineId.Create(command.LineId),
                targets.TestItemId,
                targets.StandardFamilyId,
                targets.StandardId,
                command.RuleSetRef,
                command.Priority,
                command.IsDefault,
                command.Description,
                ToDomainBindings(command.CapabilityBindings)),
            cancellationToken);
    }

    /// <summary>更新套餐行并校验目标引用存在。</summary>
    public async Task<Result<BuyerDto>> UpdatePackageLineAsync(
        UpdatePackageLineCommand command,
        CancellationToken cancellationToken = default)
    {
        if (command is null)
            return Fail(HostErrorCodes.InvalidRequest, "Update package line command is required.");

        var targets = ParseLineTargets(command.TestItemId, command.StandardFamilyId, command.StandardId);
        if (targets.Error is not null)
            return Result<BuyerDto>.Fail(targets.Error);

        var targetError = await ValidateLineTargetsAsync(targets, cancellationToken);
        if (targetError is not null)
            return Result<BuyerDto>.Fail(targetError);

        return await ExecuteAsync(
            command.BuyerId,
            buyer => buyer.UpdatePackageLine(
                BuyerPackageId.Create(command.PackageId),
                BuyerPackageLineId.Create(command.LineId),
                targets.TestItemId,
                targets.StandardFamilyId,
                targets.StandardId,
                command.RuleSetRef,
                command.Priority,
                command.IsDefault,
                command.Description,
                ToDomainBindings(command.CapabilityBindings)),
            cancellationToken);
    }

    /// <summary>移除套餐行。</summary>
    public async Task<Result<BuyerDto>> RemovePackageLineAsync(
        string buyerId,
        string packageId,
        string lineId,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var id = BuyerId.Create(buyerId);
            var buyer = await _repository.GetByIdAsync(id, cancellationToken);
            if (buyer is null)
                return Fail(HostErrorCodes.NotFound, $"Buyer '{id.Value}' was not found.");

            var packageKey = BuyerPackageId.Create(packageId);
            var lineKey = BuyerPackageLineId.Create(lineId);
            if (buyer.FindPackageLine(packageKey, lineKey) is null)
            {
                return Fail(
                    HostErrorCodes.NotFound,
                    $"Package line '{lineKey.Value}' was not found in package '{packageKey.Value}'.");
            }

            buyer.RemovePackageLine(packageKey, lineKey);
            _repository.Update(buyer);
            await _unitOfWork.SaveChangesAsync(cancellationToken);
            return Result<BuyerDto>.Ok(ToDto(buyer));
        }
        catch (DomainException ex)
        {
            return FromDomainException(ex);
        }
    }

    /// <summary>添加买家 manual 策略。</summary>
    public async Task<Result<BuyerDto>> AddManualPolicyAsync(
        AddBuyerManualPolicyCommand command,
        CancellationToken cancellationToken = default)
    {
        if (command is null)
            return Fail(HostErrorCodes.InvalidRequest, "Add policy command is required.");

        var paramError = await ValidateTargetParametersAsync(command.TargetParameters, cancellationToken);
        if (paramError is not null)
            return Result<BuyerDto>.Fail(paramError);

        return await ExecuteAsync(
            command.BuyerId,
            buyer => buyer.AddManualPolicy(
                command.PolicyKey,
                command.PolicyType,
                command.RuleSetRef,
                command.TargetScope,
                command.TargetParameters,
                command.IsEnabled),
            cancellationToken);
    }

    /// <summary>更新买家 manual 策略。</summary>
    public async Task<Result<BuyerDto>> UpdateManualPolicyAsync(
        UpdateBuyerManualPolicyCommand command,
        CancellationToken cancellationToken = default)
    {
        if (command is null)
            return Fail(HostErrorCodes.InvalidRequest, "Update policy command is required.");

        var paramError = await ValidateTargetParametersAsync(command.TargetParameters, cancellationToken);
        if (paramError is not null)
            return Result<BuyerDto>.Fail(paramError);

        return await ExecuteAsync(
            command.BuyerId,
            buyer => buyer.UpdateManualPolicy(
                command.PolicyKey,
                command.PolicyType,
                command.RuleSetRef,
                command.TargetScope,
                command.TargetParameters,
                command.IsEnabled),
            cancellationToken);
    }

    /// <summary>移除买家 manual 策略。</summary>
    public async Task<Result<BuyerDto>> RemoveManualPolicyAsync(
        string buyerId,
        string policyKey,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var id = BuyerId.Create(buyerId);
            var buyer = await _repository.GetByIdAsync(id, cancellationToken);
            if (buyer is null)
                return Fail(HostErrorCodes.NotFound, $"Buyer '{id.Value}' was not found.");

            if (!buyer.RemoveManualPolicy(policyKey))
            {
                return Fail(
                    HostErrorCodes.NotFound,
                    $"Manual policy '{policyKey}' was not found in buyer '{id.Value}'.");
            }

            _repository.Update(buyer);
            await _unitOfWork.SaveChangesAsync(cancellationToken);
            return Result<BuyerDto>.Ok(ToDto(buyer));
        }
        catch (DomainException ex)
        {
            return FromDomainException(ex);
        }
    }

    /// <summary>统一读取买家 → 执行变更 → 保存流程。</summary>
    private async Task<Result<BuyerDto>> ExecuteAsync(
        string buyerId,
        Action<Buyer> action,
        CancellationToken cancellationToken)
    {
        try
        {
            var id = BuyerId.Create(buyerId);
            var entity = await _repository.GetByIdAsync(id, cancellationToken);
            if (entity is null)
                return Fail(HostErrorCodes.NotFound, $"Buyer '{id.Value}' was not found.");

            action(entity);
            _repository.Update(entity);
            await _unitOfWork.SaveChangesAsync(cancellationToken);
            return Result<BuyerDto>.Ok(ToDto(entity));
        }
        catch (DomainException ex)
        {
            return FromDomainException(ex);
        }
    }

    /// <summary>解析三个目标标识字符串；全部为空由领域校验报错。</summary>
    private static LineTargets ParseLineTargets(string? testItemId, string? standardFamilyId, string? standardId)
    {
        try
        {
            var testItem = string.IsNullOrWhiteSpace(testItemId) ? null : TestItemId.Create(testItemId);
            var family = string.IsNullOrWhiteSpace(standardFamilyId) ? null : StandardFamilyId.Create(standardFamilyId);
            var standard = string.IsNullOrWhiteSpace(standardId) ? null : StandardId.Create(standardId);
            return new LineTargets(testItem, family, standard, null);
        }
        catch (DomainException ex)
        {
            return new LineTargets(
                null,
                null,
                null,
                new ApplicationError(HostErrorCodes.DomainRuleViolation, ex.Message));
        }
    }

    /// <summary>校验套餐行目标引用的 TestItem/StandardFamily/Standard 是否存在。</summary>
    private async Task<ApplicationError?> ValidateLineTargetsAsync(
        LineTargets targets,
        CancellationToken cancellationToken)
    {
        if (targets.TestItemId is not null &&
            !await _testItems.ExistsAsync(targets.TestItemId, cancellationToken))
        {
            return new ApplicationError(
                HostErrorCodes.NotFound,
                $"Test item '{targets.TestItemId.Value}' was not found.");
        }

        if (targets.StandardFamilyId is not null &&
            !await _standardFamilies.ExistsAsync(targets.StandardFamilyId, cancellationToken))
        {
            return new ApplicationError(
                HostErrorCodes.NotFound,
                $"Standard family '{targets.StandardFamilyId.Value}' was not found.");
        }

        if (targets.StandardId is not null &&
            !await _standards.ExistsAsync(targets.StandardId, cancellationToken))
        {
            return new ApplicationError(
                HostErrorCodes.NotFound,
                $"Standard '{targets.StandardId.Value}' was not found.");
        }

        return null;
    }

    /// <summary>校验策略目标参数引用均存在且 Active。</summary>
    private async Task<ApplicationError?> ValidateTargetParametersAsync(
        IReadOnlyList<string>? targetParameters,
        CancellationToken cancellationToken)
    {
        if (targetParameters is null)
            return null;

        foreach (var paramName in targetParameters)
        {
            var error = await ParameterReferenceValidation.ValidateActiveParameterAsync(
                _paramDefinitions,
                paramName,
                cancellationToken);
            if (error is not null)
                return error;
        }

        return null;
    }

    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<BuyerDto>>> ListAsync(
        CancellationToken cancellationToken = default)
    {
        var entities = await _repository.ListAsync(cancellationToken);
        return Result<IReadOnlyList<BuyerDto>>.Ok(
            entities.Select(ToDto).ToArray());
    }

    private static BuyerDto ToDto(Buyer entity)
        => new(
            entity.Id.Value,
            entity.Code,
            entity.Name,
            entity.Description,
            entity.Status,
            entity.DefaultPackageSelectionPolicy,
            entity.Packages.Select(package => new BuyerPackageDto(
                package.PackageId.Value,
                package.MenuName,
                package.PackageCode,
                package.Version,
                package.Status,
                package.Lines.Select(line => new PackageItemLineDto(
                    line.LineId.Value,
                    line.TestItemId?.Value,
                    line.StandardFamilyId?.Value,
                    line.StandardId?.Value,
                    line.RuleSetRef,
                    line.Priority,
                    line.IsDefault,
                    line.Description,
                    line.CapabilityBindings.Select(binding => new CapabilityBindingDto(
                        binding.Capability,
                        binding.ProviderReference)).ToArray())).ToArray())).ToArray(),
            entity.ManualPolicies.Select(policy => new BuyerManualPolicyDto(
                policy.PolicyKey,
                policy.PolicyType,
                policy.RuleSetRef,
                policy.TargetScope,
                policy.TargetParameters.ToArray(),
                policy.IsEnabled)).ToArray(),
            entity.CreatedAtUtc,
            entity.UpdatedAtUtc);

    private static IReadOnlyList<CapabilityProviderBinding>? ToDomainBindings(
        IReadOnlyList<CapabilityBindingDto>? bindings)
        => bindings?.Select(binding => new CapabilityProviderBinding(
                binding.Capability,
                binding.ProviderReference))
            .ToArray();

    private static Result<BuyerDto> Fail(string code, string message)
        => Result<BuyerDto>.Fail(code, message);

    private static Result<BuyerDto> FromDomainException(DomainException exception)
        => Result<BuyerDto>.Fail(
            HostErrorCodes.DomainRuleViolation,
            exception.Message,
            exception.Code is null ? null : new[] { exception.Code });

    private sealed record LineTargets(
        TestItemId? TestItemId,
        StandardFamilyId? StandardFamilyId,
        StandardId? StandardId,
        ApplicationError? Error);
}
