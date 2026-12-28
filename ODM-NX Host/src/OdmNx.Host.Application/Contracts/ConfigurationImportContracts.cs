using OdmNx.Host.Domain.Enums;

namespace OdmNx.Host.Application.Contracts;

/// <summary>
/// 中性配置导入请求：由外部 Shell（如 NX-lims-Server 的旧库迁移适配层）构造，
/// Host 只接收已转换的 Host 中性配置数据，不感知旧数据库与旧业务类型。
/// </summary>
public sealed record ConfigurationImportRequest
{
    /// <summary>参数定义集合。</summary>
    public IReadOnlyList<ImportParamDefinition> ParamDefinitions { get; init; } = Array.Empty<ImportParamDefinition>();

    /// <summary>测试项及需求集合。</summary>
    public IReadOnlyList<ImportTestItem> TestItems { get; init; } = Array.Empty<ImportTestItem>();

    /// <summary>标准族及贡献集合。</summary>
    public IReadOnlyList<ImportStandardFamily> StandardFamilies { get; init; } = Array.Empty<ImportStandardFamily>();

    /// <summary>标准集合。</summary>
    public IReadOnlyList<ImportStandard> Standards { get; init; } = Array.Empty<ImportStandard>();

    /// <summary>买家、套餐与 manual 策略集合。</summary>
    public IReadOnlyList<ImportBuyer> Buyers { get; init; } = Array.Empty<ImportBuyer>();

    /// <summary>规则集发布快照集合（规则 JSON 需为 Core RuleSetSnapshot 规范 JSON）。</summary>
    public IReadOnlyList<ImportRuleSetPublication> RuleSetPublications { get; init; } =
        Array.Empty<ImportRuleSetPublication>();
}

/// <summary>导入参数定义。</summary>
public sealed record ImportParamDefinition(
    string ParamName,
    ParamValueType ValueType,
    string DisplayName,
    string? Description = null,
    string? Unit = null,
    int? Precision = null,
    IReadOnlyList<object?>? AllowedValues = null,
    ParamDefinitionStatus Status = ParamDefinitionStatus.Active);

/// <summary>导入测试项。</summary>
public sealed record ImportTestItem(
    string TestItemId,
    string NameEn,
    string NameChn,
    string? Description,
    TestGroup Group,
    bool IsFeasible = true,
    TestItemStatus Status = TestItemStatus.Active,
    IReadOnlyList<ImportRequirementGroup>? RequirementGroups = null);

/// <summary>导入需求组。</summary>
public sealed record ImportRequirementGroup(
    string GroupKey,
    string? DisplayName = null,
    RequirementGroupRole Role = RequirementGroupRole.Result,
    string? ActivationConditionJson = null,
    IReadOnlyList<string>? RequiredCapabilities = null,
    IReadOnlyList<ImportTestItemRequirement>? Requirements = null);

/// <summary>导入测试项参数需求。</summary>
public sealed record ImportTestItemRequirement(
    string ParamName,
    bool IsRequired,
    RequirementMissingPolicy MissingPolicy,
    object? DefaultValue = null,
    string? SourcePreference = null,
    bool IsSealed = false,
    IReadOnlyList<ParameterSourceKind>? SourcePrecedence = null,
    bool IsEligibleAsCondition = true);

/// <summary>导入参数贡献。</summary>
public sealed record ImportParameterContribution(
    string ParamName,
    bool IsDefaultProducer = false,
    int? Priority = null,
    IReadOnlyList<string>? RequiredInputs = null,
    bool IsSealed = false,
    bool IsEligibleAsCondition = true);

/// <summary>导入标准族。</summary>
public sealed record ImportStandardFamily(
    string StandardFamilyId,
    string Name,
    string? Description = null,
    string? RuleSetRef = null,
    ScopeStatus Status = ScopeStatus.Active,
    IReadOnlyList<string>? ProvidedCapabilities = null,
    int? SourcePriority = null,
    IReadOnlyList<ImportParameterContribution>? Contributions = null);

/// <summary>导入标准。</summary>
public sealed record ImportStandard(
    string StandardId,
    string Name,
    string? StandardCode = null,
    string? FamilyId = null,
    string? Description = null,
    string? RuleSetRef = null,
    ScopeStatus Status = ScopeStatus.Active,
    IReadOnlyList<string>? ProvidedCapabilities = null,
    int? SourcePriority = null,
    IReadOnlyList<ImportParameterContribution>? Contributions = null);

/// <summary>导入买家。</summary>
public sealed record ImportBuyer(
    string BuyerId,
    string Name,
    string? Description = null,
    ScopeStatus Status = ScopeStatus.Active,
    PackageSelectionPolicyMode DefaultPackageSelectionPolicy = PackageSelectionPolicyMode.ConflictError,
    IReadOnlyList<ImportBuyerPackage>? Packages = null,
    IReadOnlyList<ImportBuyerManualPolicy>? ManualPolicies = null);

/// <summary>导入买家套餐。</summary>
public sealed record ImportBuyerPackage(
    string PackageId,
    string? MenuName = null,
    string? PackageCode = null,
    string? Version = null,
    ScopeStatus Status = ScopeStatus.Active,
    IReadOnlyList<ImportPackageLine>? Lines = null);

/// <summary>导入买家套餐行。</summary>
public sealed record ImportPackageLine(
    string LineId,
    string? TestItemId = null,
    string? StandardFamilyId = null,
    string? StandardId = null,
    string? RuleSetRef = null,
    int? Priority = null,
    bool IsDefault = false,
    string? Description = null);

/// <summary>导入买家 manual 策略。</summary>
public sealed record ImportBuyerManualPolicy(
    string PolicyKey,
    BuyerManualPolicyType PolicyType,
    string RuleSetRef,
    string? TargetScope = null,
    IReadOnlyList<string>? TargetParameters = null,
    bool IsEnabled = true);

/// <summary>导入规则集发布快照。</summary>
public sealed record ImportRuleSetPublication(
    RuleSetScopeType ScopeType,
    string? ScopeKey,
    string Version,
    string? SchemaVersion,
    string RuleSetJson,
    bool Publish = true,
    bool Activate = true,
    string? Actor = "legacy-import");

/// <summary>配置导入条目处理状态。</summary>
public enum ConfigurationImportItemStatus
{
    /// <summary>校验通过，待写入（dry-run）或已写入（apply）。</summary>
    Planned = 1,

    /// <summary>已成功写入。</summary>
    Applied = 2,

    /// <summary>目标已存在，幂等跳过。</summary>
    SkippedExisting = 3,

    /// <summary>存在非阻断告警。</summary>
    Warning = 4,

    /// <summary>存在阻断错误。</summary>
    Error = 5
}

/// <summary>单条导入处理结果。</summary>
public sealed record ConfigurationImportItemResult(
    string EntityType,
    string Key,
    ConfigurationImportItemStatus Status,
    string? Message = null);

/// <summary>配置导入诊断/冲突/错误项。</summary>
public sealed record ConfigurationImportIssue(
    string Code,
    string Message,
    string? Target = null);

/// <summary>配置导入稳定诊断码。</summary>
public static class ConfigurationImportIssueCodes
{
    /// <summary>请求内归一化后重复的标识。</summary>
    public const string DuplicateKey = "IMPORT_DUPLICATE_KEY";

    /// <summary>实体构造/字段校验失败。</summary>
    public const string InvalidEntity = "IMPORT_INVALID_ENTITY";

    /// <summary>规则集 JSON 或静态校验失败。</summary>
    public const string InvalidRuleSet = "IMPORT_INVALID_RULESET";

    /// <summary>规则集发布 Reference 已存在但内容不同。</summary>
    public const string ReferenceConflict = "IMPORT_REFERENCE_CONFLICT";

    /// <summary>目标作用域已存在不同版本的 Active 发布。</summary>
    public const string ActiveScopeConflict = "IMPORT_ACTIVE_SCOPE_CONFLICT";

    /// <summary>引用的作用域/实体在请求与新库中均不存在。</summary>
    public const string MissingReference = "IMPORT_MISSING_REFERENCE";

    /// <summary>目标已存在，已幂等跳过。</summary>
    public const string SkippedExisting = "IMPORT_SKIPPED_EXISTING";
}

/// <summary>配置导入/dry-run 报告。</summary>
public sealed record ConfigurationImportReport(
    bool DryRun,
    bool CanApply,
    int PlannedCount,
    int AppliedCount,
    int SkippedCount,
    int WarningCount,
    int ErrorCount,
    IReadOnlyList<ConfigurationImportItemResult> Items,
    IReadOnlyList<ConfigurationImportIssue> Issues);
