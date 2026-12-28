using OdmNx.Host.Domain.Enums;
using OdmNx.Host.Domain.Primitives;
using OdmNx.Host.Domain.ValueObjects;

namespace OdmNx.Host.Domain.Aggregates.Buyers;

/// <summary>
/// 买家聚合根：承载买家基本信息、多套餐（BuyerPackage）与买家 manual 策略/覆盖引用。
/// 套餐选择冲突默认以 ConflictError 暴露，不静默取第一个。
/// </summary>
public sealed class Buyer : AuditableAggregateRoot<BuyerId>
{
    private readonly List<BuyerPackage> _packages = new();
    private readonly List<BuyerManualPolicy> _manualPolicies = new();

    private Buyer()
    {
    }

    private Buyer(
        BuyerId id,
        string name,
        string? description,
        ScopeStatus status,
        PackageSelectionPolicyMode defaultPackageSelectionPolicy)
        : base(id)
    {
        Name = name;
        Description = description;
        Status = status;
        DefaultPackageSelectionPolicy = defaultPackageSelectionPolicy;
    }

    /// <summary>买家编码（与标识一致）。</summary>
    public string Code => Id.Value;

    /// <summary>买家名称。</summary>
    public string Name { get; private set; } = string.Empty;

    /// <summary>描述（可选）。</summary>
    public string? Description { get; private set; }

    /// <summary>生命周期状态。</summary>
    public ScopeStatus Status { get; private set; }

    /// <summary>默认多套餐冲突/选择策略（默认 ConflictError）。</summary>
    public PackageSelectionPolicyMode DefaultPackageSelectionPolicy { get; private set; }

    /// <summary>套餐集合（只读视图）。</summary>
    public IReadOnlyList<BuyerPackage> Packages => _packages.AsReadOnly();

    /// <summary>买家 manual 策略/覆盖规则集引用集合（只读视图）。</summary>
    public IReadOnlyList<BuyerManualPolicy> ManualPolicies => _manualPolicies.AsReadOnly();

    /// <summary>创建买家（默认 Draft、默认 ConflictError 策略）。</summary>
    public static Buyer Create(
        BuyerId id,
        string name,
        string? description = null,
        ScopeStatus status = ScopeStatus.Draft,
        PackageSelectionPolicyMode defaultPackageSelectionPolicy = PackageSelectionPolicyMode.ConflictError)
    {
        ArgumentNullException.ThrowIfNull(id);
        BuyerValidation.ValidateEnum(status, "BUYER_STATUS_INVALID");
        BuyerValidation.ValidateEnum(defaultPackageSelectionPolicy, "BUYER_PACKAGE_POLICY_INVALID");

        return new Buyer(
            id,
            BuyerValidation.NormalizeRequired(
                name,
                BuyerValidation.NameMaxLength,
                "Name",
                "BUYER_NAME_EMPTY",
                "BUYER_NAME_TOO_LONG"),
            BuyerValidation.NormalizeOptional(
                description,
                BuyerValidation.DescriptionMaxLength,
                "Description",
                "BUYER_DESCRIPTION_TOO_LONG"),
            status,
            defaultPackageSelectionPolicy);
    }

    /// <summary>更新买家基本信息与默认套餐选择策略。</summary>
    public void UpdateBasicInfo(
        string name,
        string? description,
        PackageSelectionPolicyMode defaultPackageSelectionPolicy)
    {
        BuyerValidation.ValidateEnum(defaultPackageSelectionPolicy, "BUYER_PACKAGE_POLICY_INVALID");
        Name = BuyerValidation.NormalizeRequired(
            name,
            BuyerValidation.NameMaxLength,
            "Name",
            "BUYER_NAME_EMPTY",
            "BUYER_NAME_TOO_LONG");
        Description = BuyerValidation.NormalizeOptional(
            description,
            BuyerValidation.DescriptionMaxLength,
            "Description",
            "BUYER_DESCRIPTION_TOO_LONG");
        DefaultPackageSelectionPolicy = defaultPackageSelectionPolicy;
    }

    /// <summary>变更买家状态。</summary>
    public void ChangeStatus(ScopeStatus status)
    {
        BuyerValidation.ValidateEnum(status, "BUYER_STATUS_INVALID");
        Status = status;
    }

    /// <summary>添加套餐；PackageId 在买家内必须唯一（忽略大小写）。</summary>
    public BuyerPackage AddPackage(
        BuyerPackageId packageId,
        string? menuName = null,
        string? packageCode = null,
        string? version = null,
        ScopeStatus status = ScopeStatus.Draft)
    {
        ArgumentNullException.ThrowIfNull(packageId);
        if (_packages.Any(package => package.PackageId.Equals(packageId)))
        {
            throw new DomainException(
                $"Package '{packageId.Value}' already exists in buyer '{Id.Value}'.",
                "BUYER_PACKAGE_DUPLICATE");
        }

        var package = new BuyerPackage(packageId, menuName, packageCode, version, status);
        _packages.Add(package);
        return package;
    }

    /// <summary>更新套餐基本信息。</summary>
    public BuyerPackage UpdatePackage(
        BuyerPackageId packageId,
        string? menuName,
        string? packageCode,
        string? version,
        ScopeStatus status)
    {
        var package = GetPackage(packageId);
        package.Update(menuName, packageCode, version, status);
        return package;
    }

    /// <summary>移除套餐；不存在返回 false。</summary>
    public bool RemovePackage(BuyerPackageId packageId)
    {
        var package = FindPackage(packageId);
        return package is not null && _packages.Remove(package);
    }

    /// <summary>按 PackageId 查找套餐（忽略大小写）。</summary>
    public BuyerPackage? FindPackage(BuyerPackageId? packageId)
    {
        if (packageId is null)
            return null;

        return _packages.FirstOrDefault(package => package.PackageId.Equals(packageId));
    }

    /// <summary>按 PackageId 获取套餐；不存在抛出领域异常。</summary>
    public BuyerPackage GetPackage(BuyerPackageId packageId)
        => FindPackage(packageId)
           ?? throw new DomainException(
               $"Package '{packageId?.Value}' was not found in buyer '{Id.Value}'.",
               "BUYER_PACKAGE_NOT_FOUND");

    /// <summary>向套餐添加套餐行。</summary>
    public PackageItemLine AddPackageLine(
        BuyerPackageId packageId,
        BuyerPackageLineId lineId,
        TestItemId? testItemId = null,
        StandardFamilyId? standardFamilyId = null,
        StandardId? standardId = null,
        string? ruleSetRef = null,
        int? priority = null,
        bool isDefault = false,
        string? description = null,
        IEnumerable<CapabilityProviderBinding>? capabilityBindings = null)
        => GetPackage(packageId).AddLine(
            lineId,
            testItemId,
            standardFamilyId,
            standardId,
            ruleSetRef,
            priority,
            isDefault,
            description,
            capabilityBindings);

    /// <summary>更新套餐行。</summary>
    public PackageItemLine UpdatePackageLine(
        BuyerPackageId packageId,
        BuyerPackageLineId lineId,
        TestItemId? testItemId = null,
        StandardFamilyId? standardFamilyId = null,
        StandardId? standardId = null,
        string? ruleSetRef = null,
        int? priority = null,
        bool isDefault = false,
        string? description = null,
        IEnumerable<CapabilityProviderBinding>? capabilityBindings = null)
        => GetPackage(packageId).UpdateLine(
            lineId,
            testItemId,
            standardFamilyId,
            standardId,
            ruleSetRef,
            priority,
            isDefault,
            description,
            capabilityBindings);

    /// <summary>移除套餐行。</summary>
    public bool RemovePackageLine(BuyerPackageId packageId, BuyerPackageLineId lineId)
        => GetPackage(packageId).RemoveLine(lineId);

    /// <summary>按 PackageId + LineId 查找套餐行。</summary>
    public PackageItemLine? FindPackageLine(BuyerPackageId packageId, BuyerPackageLineId lineId)
        => FindPackage(packageId)?.FindLine(lineId);

    /// <summary>添加买家 manual 策略/覆盖引用；PolicyKey 在买家内必须唯一。</summary>
    public BuyerManualPolicy AddManualPolicy(
        string policyKey,
        BuyerManualPolicyType policyType,
        string ruleSetRef,
        string? targetScope = null,
        IEnumerable<string>? targetParameters = null,
        bool isEnabled = true)
    {
        var normalizedKey = policyKey?.Trim();
        if (_manualPolicies.Any(policy =>
                string.Equals(policy.PolicyKey, normalizedKey, StringComparison.OrdinalIgnoreCase)))
        {
            throw new DomainException(
                $"Manual policy '{normalizedKey}' already exists in buyer '{Id.Value}'.",
                "BUYER_POLICY_DUPLICATE");
        }

        var policy = new BuyerManualPolicy(
            policyKey!,
            policyType,
            ruleSetRef,
            targetScope,
            targetParameters,
            isEnabled);
        _manualPolicies.Add(policy);
        return policy;
    }

    /// <summary>更新买家 manual 策略；不存在抛出领域异常。</summary>
    public BuyerManualPolicy UpdateManualPolicy(
        string policyKey,
        BuyerManualPolicyType policyType,
        string ruleSetRef,
        string? targetScope,
        IEnumerable<string>? targetParameters,
        bool isEnabled)
    {
        var policy = GetManualPolicy(policyKey);
        policy.Update(policyType, ruleSetRef, targetScope, targetParameters, isEnabled);
        return policy;
    }

    /// <summary>移除买家 manual 策略；不存在返回 false。</summary>
    public bool RemoveManualPolicy(string policyKey)
    {
        var policy = FindManualPolicy(policyKey);
        return policy is not null && _manualPolicies.Remove(policy);
    }

    /// <summary>按 PolicyKey 查找策略（忽略大小写）。</summary>
    public BuyerManualPolicy? FindManualPolicy(string? policyKey)
    {
        if (string.IsNullOrWhiteSpace(policyKey))
            return null;

        return _manualPolicies.FirstOrDefault(policy =>
            string.Equals(policy.PolicyKey, policyKey.Trim(), StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>按 PolicyKey 获取策略；不存在抛出领域异常。</summary>
    public BuyerManualPolicy GetManualPolicy(string policyKey)
        => FindManualPolicy(policyKey)
           ?? throw new DomainException(
               $"Manual policy '{policyKey}' was not found in buyer '{Id.Value}'.",
               "BUYER_POLICY_NOT_FOUND");
}
