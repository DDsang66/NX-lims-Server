using System.Text.Json;
using System.Text.Json.Serialization;
using OdmNx.Host.Domain.Enums;

namespace OdmNx.Host.Application.Contracts;

/// <summary>Host 配置全量导出包（中性 JSON，供备份、迁移与 ODM 初始化导入）。</summary>
public sealed record ConfigurationExportBundle
{
    /// <summary>导出包格式版本。</summary>
    public string ExportVersion { get; init; } = "1.0";

    /// <summary>导出时间（UTC）。</summary>
    public DateTime ExportedAtUtc { get; init; }

    public IReadOnlyList<ImportParamDefinition> ParamDefinitions { get; init; } =
        Array.Empty<ImportParamDefinition>();

    public IReadOnlyList<ImportTestItem> TestItems { get; init; } =
        Array.Empty<ImportTestItem>();

    public IReadOnlyList<ImportStandardFamily> StandardFamilies { get; init; } =
        Array.Empty<ImportStandardFamily>();

    public IReadOnlyList<ImportStandard> Standards { get; init; } =
        Array.Empty<ImportStandard>();

    public IReadOnlyList<ExportProcedureProfile> ProcedureProfiles { get; init; } =
        Array.Empty<ExportProcedureProfile>();

    public IReadOnlyList<ImportBuyer> Buyers { get; init; } =
        Array.Empty<ImportBuyer>();

    public IReadOnlyList<ExportBinding> Bindings { get; init; } =
        Array.Empty<ExportBinding>();

    public IReadOnlyList<ExportRequirementPolicy> RequirementPolicies { get; init; } =
        Array.Empty<ExportRequirementPolicy>();

    public IReadOnlyList<ExportApplicabilityPolicy> ApplicabilityPolicies { get; init; } =
        Array.Empty<ExportApplicabilityPolicy>();

    public IReadOnlyList<ExportRuleSetPublication> RuleSetPublications { get; init; } =
        Array.Empty<ExportRuleSetPublication>();
}

public sealed record ExportProcedureProfile(
    string ProcedureProfileId,
    string Name,
    string? Description,
    string? RuleSetRef,
    ScopeStatus Status,
    IReadOnlyList<string> ProvidedCapabilities,
    int? SourcePriority,
    IReadOnlyList<ImportParameterContribution> Contributions);

public sealed record ExportCapabilityBinding(string Capability, string ProviderReference);

public sealed record ExportBinding(
    Guid Id,
    string TestItemId,
    string? StandardId,
    string? StandardFamilyId,
    string? SupplementRuleSetRef,
    string? ProducerPreference,
    int? Priority,
    ScopeStatus Status,
    DateTime? EffectiveDateUtc,
    IReadOnlyList<ImportTestItemRequirement> ExtraParameterRequirements,
    IReadOnlyList<ExportCapabilityBinding> CapabilityBindings);

public sealed record ExportRequirementPolicy(
    string PolicyKey,
    RuleSetScopeType ScopeType,
    string ScopeKey,
    Guid RuleSetPublicationId,
    bool IsEnabled,
    ScopeStatus Status);

public sealed record ExportApplicabilityPolicy(
    string PolicyKey,
    RuleSetScopeType ScopeType,
    string ScopeKey,
    ApplicabilityTargetType TargetType,
    string? TargetKey,
    string ConditionJson,
    ApplicabilityOutcome Outcome,
    string ReasonCode,
    string? ReasonText,
    string Version,
    ScopeStatus Status);

public sealed record ExportAuthoringSource(
    AuthoringSourceFormat Format,
    string SourceText,
    string? TemplateText,
    string SourceSchemaVersion,
    string CompilerVersion);

public sealed record ExportRuleSetPublication(
    Guid Id,
    string Reference,
    RuleSetScopeType ScopeType,
    string ScopeKey,
    string Version,
    string SchemaVersion,
    string ContentHash,
    RuleSetPublicationStatus Status,
    string RuleSetJson,
    DateTime? PublishedAtUtc,
    string? PublishedBy,
    DateTime? ActivatedAtUtc,
    string? ActivatedBy,
    ExportAuthoringSource? AuthoringSource);

/// <summary>配置导出 JSON 序列化辅助：camelCase、枚举字符串、缩进可读。</summary>
public static class ConfigurationExportJson
{
    /// <summary>导出 JSON 序列化配置。</summary>
    public static JsonSerializerOptions Options { get; } = CreateOptions();

    /// <summary>序列化配置导出包为可读 JSON。</summary>
    public static string Serialize(ConfigurationExportBundle bundle)
        => JsonSerializer.Serialize(bundle, Options);

    private static JsonSerializerOptions CreateOptions()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web)
        {
            WriteIndented = true,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
        };
        options.Converters.Add(new JsonStringEnumConverter());
        return options;
    }
}
