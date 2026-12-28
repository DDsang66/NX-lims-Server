using OdmNx.Host.Domain.Enums;

namespace OdmNx.Host.Application.Contracts;

/// <summary>作用域参数贡献声明 DTO。</summary>
public sealed record StandardParameterContributionDto(
    string ParamName,
    bool IsDefaultProducer,
    int? Priority,
    IReadOnlyList<string> RequiredInputs,
    bool IsSealed,
    bool IsEligibleAsCondition);

/// <summary>标准 DTO。</summary>
public sealed record StandardDto(
    string StandardId,
    string StandardCode,
    string Name,
    string? Description,
    string? FamilyId,
    string? RuleSetRef,
    ScopeStatus Status,
    IReadOnlyList<string> ProvidedCapabilities,
    IReadOnlyList<StandardParameterContributionDto> ProvidedParameters,
    DateTime CreatedAtUtc,
    DateTime? UpdatedAtUtc,
    int? SourcePriority);

/// <summary>标准族 DTO。</summary>
public sealed record StandardFamilyDto(
    string StandardFamilyId,
    string Code,
    string Name,
    string? Description,
    string? RuleSetRef,
    ScopeStatus Status,
    IReadOnlyList<string> ProvidedCapabilities,
    IReadOnlyList<StandardParameterContributionDto> ProvidedParameters,
    DateTime CreatedAtUtc,
    DateTime? UpdatedAtUtc,
    int? SourcePriority);

/// <summary>设备/程序配置 DTO。</summary>
public sealed record ProcedureProfileDto(
    string ProcedureProfileId,
    string Name,
    string? Description,
    string? RuleSetRef,
    ScopeStatus Status,
    IReadOnlyList<string> ProvidedCapabilities,
    IReadOnlyList<StandardParameterContributionDto> ProvidedParameters,
    DateTime CreatedAtUtc,
    DateTime? UpdatedAtUtc,
    int? SourcePriority);

// ===== 标准命令 =====

/// <summary>创建标准命令。</summary>
public sealed record CreateStandardCommand(
    string StandardId,
    string Name,
    string? StandardCode = null,
    string? FamilyId = null,
    string? Description = null,
    string? RuleSetRef = null,
    ScopeStatus Status = ScopeStatus.Draft,
    IReadOnlyList<string>? ProvidedCapabilities = null,
    int? SourcePriority = null);

/// <summary>更新标准基本信息命令。</summary>
public sealed record UpdateStandardCommand(
    string StandardId,
    string Name,
    string? StandardCode = null,
    string? FamilyId = null,
    string? Description = null,
    string? RuleSetRef = null,
    IReadOnlyList<string>? ProvidedCapabilities = null,
    int? SourcePriority = null);

/// <summary>设置标准参数贡献命令（按 ParamName 新增或更新）。</summary>
public sealed record SetStandardContributionCommand(
    string StandardId,
    string ParamName,
    bool IsDefaultProducer = false,
    int? Priority = null,
    IReadOnlyList<string>? RequiredInputs = null,
    bool IsSealed = false,
    bool IsEligibleAsCondition = true);

// ===== 标准族命令 =====

/// <summary>创建标准族命令。</summary>
public sealed record CreateStandardFamilyCommand(
    string StandardFamilyId,
    string Name,
    string? Description = null,
    string? RuleSetRef = null,
    ScopeStatus Status = ScopeStatus.Draft,
    IReadOnlyList<string>? ProvidedCapabilities = null,
    int? SourcePriority = null);

/// <summary>更新标准族基本信息命令。</summary>
public sealed record UpdateStandardFamilyCommand(
    string StandardFamilyId,
    string Name,
    string? Description,
    string? RuleSetRef,
    IReadOnlyList<string>? ProvidedCapabilities = null,
    int? SourcePriority = null);

/// <summary>设置标准族参数贡献命令。</summary>
public sealed record SetStandardFamilyContributionCommand(
    string StandardFamilyId,
    string ParamName,
    bool IsDefaultProducer = false,
    int? Priority = null,
    IReadOnlyList<string>? RequiredInputs = null,
    bool IsSealed = false,
    bool IsEligibleAsCondition = true);

// ===== 设备/程序配置命令 =====

/// <summary>创建设备/程序配置命令。</summary>
public sealed record CreateProcedureProfileCommand(
    string ProcedureProfileId,
    string Name,
    string? Description = null,
    string? RuleSetRef = null,
    ScopeStatus Status = ScopeStatus.Draft,
    IReadOnlyList<string>? ProvidedCapabilities = null,
    int? SourcePriority = null);

/// <summary>更新设备/程序配置基本信息命令。</summary>
public sealed record UpdateProcedureProfileCommand(
    string ProcedureProfileId,
    string Name,
    string? Description,
    string? RuleSetRef,
    IReadOnlyList<string>? ProvidedCapabilities = null,
    int? SourcePriority = null);

/// <summary>设置设备/程序配置参数贡献命令。</summary>
public sealed record SetProcedureProfileContributionCommand(
    string ProcedureProfileId,
    string ParamName,
    bool IsDefaultProducer = false,
    int? Priority = null,
    IReadOnlyList<string>? RequiredInputs = null,
    bool IsSealed = false,
    bool IsEligibleAsCondition = true);
