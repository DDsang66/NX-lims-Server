using OdmNx.Host.Domain.Enums;

namespace OdmNx.Host.Application.Contracts;

/// <summary>套餐行 DTO。</summary>
public sealed record PackageItemLineDto(
    string LineId,
    string? TestItemId,
    string? StandardFamilyId,
    string? StandardId,
    string? RuleSetRef,
    int? Priority,
    bool IsDefault,
    string? Description,
    IReadOnlyList<CapabilityBindingDto> CapabilityBindings);

/// <summary>买家套餐 DTO。</summary>
public sealed record BuyerPackageDto(
    string PackageId,
    string? MenuName,
    string? PackageCode,
    string Version,
    ScopeStatus Status,
    IReadOnlyList<PackageItemLineDto> Lines);

/// <summary>买家 manual 策略 DTO。</summary>
public sealed record BuyerManualPolicyDto(
    string PolicyKey,
    BuyerManualPolicyType PolicyType,
    string RuleSetRef,
    string? TargetScope,
    IReadOnlyList<string> TargetParameters,
    bool IsEnabled);

/// <summary>买家 DTO。</summary>
public sealed record BuyerDto(
    string BuyerId,
    string Code,
    string Name,
    string? Description,
    ScopeStatus Status,
    PackageSelectionPolicyMode DefaultPackageSelectionPolicy,
    IReadOnlyList<BuyerPackageDto> Packages,
    IReadOnlyList<BuyerManualPolicyDto> ManualPolicies,
    DateTime CreatedAtUtc,
    DateTime? UpdatedAtUtc);

// ===== 命令 =====

/// <summary>创建买家命令。</summary>
public sealed record CreateBuyerCommand(
    string BuyerId,
    string Name,
    string? Description = null,
    ScopeStatus Status = ScopeStatus.Draft,
    PackageSelectionPolicyMode DefaultPackageSelectionPolicy = PackageSelectionPolicyMode.ConflictError);

/// <summary>更新买家基本信息命令。</summary>
public sealed record UpdateBuyerCommand(
    string BuyerId,
    string Name,
    string? Description,
    PackageSelectionPolicyMode DefaultPackageSelectionPolicy);

/// <summary>添加买家套餐命令。</summary>
public sealed record AddBuyerPackageCommand(
    string BuyerId,
    string PackageId,
    string? MenuName = null,
    string? PackageCode = null,
    string? Version = null,
    ScopeStatus Status = ScopeStatus.Draft);

/// <summary>更新买家套餐命令。</summary>
public sealed record UpdateBuyerPackageCommand(
    string BuyerId,
    string PackageId,
    string? MenuName,
    string? PackageCode,
    string? Version,
    ScopeStatus Status);

/// <summary>添加套餐行命令。</summary>
public sealed record AddPackageLineCommand(
    string BuyerId,
    string PackageId,
    string LineId,
    string? TestItemId = null,
    string? StandardFamilyId = null,
    string? StandardId = null,
    string? RuleSetRef = null,
    int? Priority = null,
    bool IsDefault = false,
    string? Description = null,
    IReadOnlyList<CapabilityBindingDto>? CapabilityBindings = null);

/// <summary>更新套餐行命令。</summary>
public sealed record UpdatePackageLineCommand(
    string BuyerId,
    string PackageId,
    string LineId,
    string? TestItemId,
    string? StandardFamilyId,
    string? StandardId,
    string? RuleSetRef,
    int? Priority,
    bool IsDefault,
    string? Description,
    IReadOnlyList<CapabilityBindingDto>? CapabilityBindings = null);

/// <summary>添加买家 manual 策略命令。</summary>
public sealed record AddBuyerManualPolicyCommand(
    string BuyerId,
    string PolicyKey,
    BuyerManualPolicyType PolicyType,
    string RuleSetRef,
    string? TargetScope = null,
    IReadOnlyList<string>? TargetParameters = null,
    bool IsEnabled = true);

/// <summary>更新买家 manual 策略命令。</summary>
public sealed record UpdateBuyerManualPolicyCommand(
    string BuyerId,
    string PolicyKey,
    BuyerManualPolicyType PolicyType,
    string RuleSetRef,
    string? TargetScope,
    IReadOnlyList<string>? TargetParameters,
    bool IsEnabled);
