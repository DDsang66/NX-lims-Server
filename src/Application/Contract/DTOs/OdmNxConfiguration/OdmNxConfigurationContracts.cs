namespace NX_lims_Softlines_Command_System.src.Application.Contract.DTOs.OdmNxConfiguration
{
    // ===== ParamDefinition =====

    public sealed record OdmNxCreateParamDefinitionRequest(
        string ParamName,
        string ValueType,
        string? DisplayName = null,
        string? Description = null,
        string? Unit = null,
        int? Precision = null,
        IReadOnlyList<object?>? AllowedValues = null);

    public sealed record OdmNxUpdateParamDefinitionRequest(
        string ValueType,
        string? DisplayName = null,
        string? Description = null,
        string? Unit = null,
        int? Precision = null,
        IReadOnlyList<object?>? AllowedValues = null);

    public sealed record OdmNxParamDefinitionView(
        string ParamName,
        string ValueType,
        string? Unit,
        int? Precision,
        string DisplayName,
        string? Description,
        IReadOnlyList<object?> AllowedValues,
        string Status,
        DateTime CreatedAtUtc,
        DateTime? UpdatedAtUtc);

    // ===== TestItem =====

    public sealed record OdmNxCreateTestItemRequest(
        string TestItemId,
        string NameEn,
        string NameChn,
        string? Description,
        string Group,
        bool IsFeasible = true,
        string Status = "Draft");

    public sealed record OdmNxUpdateTestItemRequest(
        string TestItemId,
        string NameEn,
        string NameChn,
        string? Description,
        string Group,
        bool IsFeasible);

    public sealed record OdmNxAddRequirementGroupRequest(
        string TestItemId,
        string GroupKey,
        string? DisplayName = null,
        string Role = "Result",
        string? ActivationConditionJson = null,
        IReadOnlyList<string>? RequiredCapabilities = null);

    public sealed record OdmNxUpdateRequirementGroupRequest(
        string TestItemId,
        string GroupKey,
        string? DisplayName = null,
        string Role = "Result",
        string? ActivationConditionJson = null,
        IReadOnlyList<string>? RequiredCapabilities = null);

    public sealed record OdmNxSetTestItemRequirementRequest(
        string TestItemId,
        string GroupKey,
        string ParamName,
        bool IsRequired,
        string MissingPolicy,
        object? DefaultValue = null,
        string? SourcePreference = null,
        bool IsSealed = false,
        IReadOnlyList<string>? SourcePrecedence = null,
        bool IsEligibleAsCondition = true);

    public sealed record OdmNxTestItemRequirementView(
        string ParamName,
        bool IsRequired,
        string MissingPolicy,
        object? DefaultValue,
        string? SourcePreference,
        bool IsSealed,
        IReadOnlyList<string> SourcePrecedence,
        bool IsEligibleAsCondition);

    public sealed record OdmNxRequirementGroupView(
        string GroupKey,
        string? DisplayName,
        string Role,
        string? ActivationConditionJson,
        IReadOnlyList<OdmNxTestItemRequirementView> Requirements,
        IReadOnlyList<string> RequiredCapabilities);

    public sealed record OdmNxTestItemView(
        string TestItemId,
        string NameEn,
        string NameChn,
        string? Description,
        string Group,
        bool IsFeasible,
        string Status,
        IReadOnlyList<OdmNxRequirementGroupView> RequirementGroups,
        DateTime CreatedAtUtc,
        DateTime? UpdatedAtUtc);

    // ===== Standard / StandardFamily =====

    public sealed record OdmNxContributionView(
        string ParamName,
        bool IsDefaultProducer,
        int? Priority,
        IReadOnlyList<string> RequiredInputs,
        bool IsSealed,
        bool IsEligibleAsCondition);

    public sealed record OdmNxCreateStandardFamilyRequest(
        string StandardFamilyId,
        string Name,
        string? Description = null,
        string? RuleSetRef = null,
        string Status = "Draft",
        IReadOnlyList<string>? ProvidedCapabilities = null,
        int? SourcePriority = null);

    public sealed record OdmNxUpdateStandardFamilyRequest(
        string StandardFamilyId,
        string Name,
        string? Description,
        string? RuleSetRef,
        IReadOnlyList<string>? ProvidedCapabilities = null,
        int? SourcePriority = null);

    public sealed record OdmNxSetStandardFamilyContributionRequest(
        string StandardFamilyId,
        string ParamName,
        bool IsDefaultProducer = false,
        int? Priority = null,
        IReadOnlyList<string>? RequiredInputs = null,
        bool IsSealed = false,
        bool IsEligibleAsCondition = true);

    public sealed record OdmNxStandardFamilyView(
        string StandardFamilyId,
        string Code,
        string Name,
        string? Description,
        string? RuleSetRef,
        string Status,
        IReadOnlyList<string> ProvidedCapabilities,
        IReadOnlyList<OdmNxContributionView> ProvidedParameters,
        int? SourcePriority,
        DateTime CreatedAtUtc,
        DateTime? UpdatedAtUtc);

    public sealed record OdmNxCreateStandardRequest(
        string StandardId,
        string Name,
        string? StandardCode = null,
        string? FamilyId = null,
        string? Description = null,
        string? RuleSetRef = null,
        string Status = "Draft",
        IReadOnlyList<string>? ProvidedCapabilities = null,
        int? SourcePriority = null);

    public sealed record OdmNxUpdateStandardRequest(
        string StandardId,
        string Name,
        string? StandardCode = null,
        string? FamilyId = null,
        string? Description = null,
        string? RuleSetRef = null,
        IReadOnlyList<string>? ProvidedCapabilities = null,
        int? SourcePriority = null);

    public sealed record OdmNxSetStandardContributionRequest(
        string StandardId,
        string ParamName,
        bool IsDefaultProducer = false,
        int? Priority = null,
        IReadOnlyList<string>? RequiredInputs = null,
        bool IsSealed = false,
        bool IsEligibleAsCondition = true);

    public sealed record OdmNxStandardView(
        string StandardId,
        string StandardCode,
        string Name,
        string? Description,
        string? FamilyId,
        string? RuleSetRef,
        string Status,
        IReadOnlyList<string> ProvidedCapabilities,
        IReadOnlyList<OdmNxContributionView> ProvidedParameters,
        int? SourcePriority,
        DateTime CreatedAtUtc,
        DateTime? UpdatedAtUtc);

    // ===== Buyer =====

    public sealed record OdmNxCreateBuyerRequest(
        string BuyerId,
        string Name,
        string? Description = null,
        string Status = "Draft",
        string DefaultPackageSelectionPolicy = "ConflictError");

    public sealed record OdmNxUpdateBuyerRequest(
        string BuyerId,
        string Name,
        string? Description,
        string DefaultPackageSelectionPolicy);

    public sealed record OdmNxAddBuyerPackageRequest(
        string BuyerId,
        string PackageId,
        string? MenuName = null,
        string? PackageCode = null,
        string? Version = null,
        string Status = "Draft");

    public sealed record OdmNxUpdateBuyerPackageRequest(
        string BuyerId,
        string PackageId,
        string? MenuName = null,
        string? PackageCode = null,
        string? Version = null,
        string Status = "Draft");

    public sealed record OdmNxAddPackageLineRequest(
        string BuyerId,
        string PackageId,
        string LineId,
        string? TestItemId = null,
        string? StandardFamilyId = null,
        string? StandardId = null,
        string? RuleSetRef = null,
        int? Priority = null,
        bool IsDefault = false,
        string? Description = null);

    public sealed record OdmNxUpdatePackageLineRequest(
        string BuyerId,
        string PackageId,
        string LineId,
        string? TestItemId = null,
        string? StandardFamilyId = null,
        string? StandardId = null,
        string? RuleSetRef = null,
        int? Priority = null,
        bool IsDefault = false,
        string? Description = null);

    public sealed record OdmNxAddBuyerManualPolicyRequest(
        string BuyerId,
        string PolicyKey,
        string PolicyType,
        string RuleSetRef,
        string? TargetScope = null,
        IReadOnlyList<string>? TargetParameters = null,
        bool IsEnabled = true);

    public sealed record OdmNxUpdateBuyerManualPolicyRequest(
        string BuyerId,
        string PolicyKey,
        string PolicyType,
        string RuleSetRef,
        string? TargetScope = null,
        IReadOnlyList<string>? TargetParameters = null,
        bool IsEnabled = true);

    public sealed record OdmNxPackageLineView(
        string LineId,
        string? TestItemId,
        string? StandardFamilyId,
        string? StandardId,
        string? RuleSetRef,
        int? Priority,
        bool IsDefault,
        string? Description);

    public sealed record OdmNxBuyerPackageView(
        string PackageId,
        string? MenuName,
        string? PackageCode,
        string Version,
        string Status,
        IReadOnlyList<OdmNxPackageLineView> Lines);

    public sealed record OdmNxBuyerManualPolicyView(
        string PolicyKey,
        string PolicyType,
        string RuleSetRef,
        string? TargetScope,
        IReadOnlyList<string> TargetParameters,
        bool IsEnabled);

    public sealed record OdmNxBuyerView(
        string BuyerId,
        string Code,
        string Name,
        string? Description,
        string Status,
        string DefaultPackageSelectionPolicy,
        IReadOnlyList<OdmNxBuyerPackageView> Packages,
        IReadOnlyList<OdmNxBuyerManualPolicyView> ManualPolicies,
        DateTime CreatedAtUtc,
        DateTime? UpdatedAtUtc);

    // ===== Rule Authoring / Publication =====

    public sealed record OdmNxCreateRuleDraftRequest(
        string ScopeType,
        string? ScopeKey,
        string Version,
        string? SchemaVersion,
        string Format,
        string SourceText,
        string? TemplateText = null,
        string? SourceSchemaVersion = null);

    public sealed record OdmNxUpdateRuleDraftRequest(
        Guid PublicationId,
        string Format,
        string SourceText,
        string? TemplateText = null,
        string? SourceSchemaVersion = null);

    public sealed record OdmNxRulePreviewRequest(
        string Format,
        string SourceText,
        string? TemplateText = null,
        IReadOnlyDictionary<string, object?>? Conditions = null,
        string? SourceSchemaVersion = null);

    public sealed record OdmNxRuleActionView(
        string TargetParameter,
        string ValueDescription,
        bool IsRequired);

    public sealed record OdmNxRuleDescriptionView(
        string RuleId,
        string ConditionDescription,
        IReadOnlyList<OdmNxRuleActionView> Actions);

    public sealed record OdmNxRuleDiagnosticView(
        string Code,
        string Severity,
        string Message,
        int? Line,
        int? Column,
        string? Path,
        string? RuleId);

    public sealed record OdmNxRuleMatchTraceView(
        string RuleId,
        string ParamName,
        int Priority,
        string ConditionResult,
        bool Matched,
        IReadOnlyList<string> AssignedParameters,
        IReadOnlyList<string> Warnings,
        string ReasonCode,
        string? Reason);

    public sealed record OdmNxRulePublicationView(
        Guid Id,
        string Reference,
        string ScopeType,
        string ScopeKey,
        string Version,
        string SchemaVersion,
        string ContentHash,
        string Status,
        DateTime? PublishedAtUtc,
        string? PublishedBy,
        DateTime? ActivatedAtUtc,
        string? ActivatedBy,
        DateTime CreatedAtUtc,
        DateTime? UpdatedAtUtc);

    public sealed record OdmNxRuleDraftView(
        OdmNxRulePublicationView Publication,
        string Format,
        string SourceText,
        string? TemplateText,
        string SourceSchemaVersion,
        string CompilerVersion,
        IReadOnlyList<OdmNxRuleDiagnosticView> Diagnostics,
        IReadOnlyList<OdmNxRuleDescriptionView> Descriptions);

    public sealed record OdmNxRuleEditView(
        OdmNxRulePublicationView Publication,
        string Format,
        string SourceText,
        string? TemplateText,
        string SourceSchemaVersion,
        string CompilerVersion);

    public sealed record OdmNxRulePreviewView(
        bool IsValid,
        string? CanonicalJson,
        string? ContentHash,
        IReadOnlyDictionary<string, object?> Parameters,
        IReadOnlyList<OdmNxRuleMatchTraceView> RuleTraces,
        IReadOnlyList<OdmNxRuleDiagnosticView> Diagnostics,
        IReadOnlyList<OdmNxRuleDescriptionView> Descriptions);

    // ===== Unified Condition Compilation =====

    public sealed record OdmNxConditionCompileRequest(
        string Format,
        string SourceText);

    public sealed record OdmNxConditionCompileView(
        bool IsValid,
        string? ConditionJson,
        string? Description,
        IReadOnlyList<OdmNxRuleDiagnosticView> Diagnostics);

    // ===== TestItemStandardBinding =====

    public sealed record OdmNxCapabilityBindingInput(string Capability, string ProviderReference);

    public sealed record OdmNxCapabilityBindingView(string Capability, string ProviderReference);

    public sealed record OdmNxCreateBindingRequest(
        string TestItemId,
        string? StandardId = null,
        string? StandardFamilyId = null,
        string? SupplementRuleSetRef = null,
        string? ProducerPreference = null,
        int? Priority = null,
        string Status = "Draft",
        DateTime? EffectiveDateUtc = null,
        IReadOnlyList<OdmNxCapabilityBindingInput>? CapabilityBindings = null);

    public sealed record OdmNxUpdateBindingRequest(
        Guid Id,
        string? StandardId,
        string? StandardFamilyId,
        string? SupplementRuleSetRef,
        string? ProducerPreference,
        int? Priority,
        string Status,
        DateTime? EffectiveDateUtc,
        IReadOnlyList<OdmNxCapabilityBindingInput>? CapabilityBindings = null);

    public sealed record OdmNxSetBindingRequirementRequest(
        Guid BindingId,
        string ParamName,
        bool IsRequired,
        string MissingPolicy,
        object? DefaultValue = null,
        string? SourcePreference = null,
        bool IsSealed = false,
        IReadOnlyList<string>? SourcePrecedence = null,
        bool IsEligibleAsCondition = true);

    public sealed record OdmNxBindingView(
        Guid Id,
        string TestItemId,
        string? StandardId,
        string? StandardFamilyId,
        string? SupplementRuleSetRef,
        string? ProducerPreference,
        int? Priority,
        string Status,
        DateTime? EffectiveDateUtc,
        IReadOnlyList<OdmNxTestItemRequirementView> ExtraParameterRequirements,
        IReadOnlyList<OdmNxCapabilityBindingView> CapabilityBindings,
        DateTime CreatedAtUtc,
        DateTime? UpdatedAtUtc);

    // ===== RequirementPolicy =====

    public sealed record OdmNxCreateRequirementPolicyRequest(
        string PolicyKey,
        string ScopeType,
        string? ScopeKey,
        Guid RuleSetPublicationId,
        bool IsEnabled = true);

    public sealed record OdmNxUpdateRequirementPolicyRequest(
        Guid Id,
        Guid RuleSetPublicationId,
        bool IsEnabled);

    public sealed record OdmNxRequirementPolicyView(
        Guid Id,
        string PolicyKey,
        string ScopeType,
        string ScopeKey,
        Guid RuleSetPublicationId,
        bool IsEnabled,
        string Status,
        DateTime CreatedAtUtc,
        DateTime? UpdatedAtUtc);

    // ===== ApplicabilityPolicy =====

    public sealed record OdmNxCreateApplicabilityPolicyRequest(
        string PolicyKey,
        string ScopeType,
        string? ScopeKey,
        string TargetType,
        string? TargetKey,
        string ConditionJson,
        string Outcome,
        string ReasonCode,
        string? ReasonText = null,
        string? Version = null);

    public sealed record OdmNxUpdateApplicabilityPolicyRequest(
        Guid Id,
        string TargetType,
        string? TargetKey,
        string ConditionJson,
        string Outcome,
        string ReasonCode,
        string? ReasonText);

    public sealed record OdmNxApplicabilityPolicyView(
        Guid Id,
        string PolicyKey,
        string ScopeType,
        string ScopeKey,
        string TargetType,
        string? TargetKey,
        string ConditionJson,
        string Outcome,
        string ReasonCode,
        string? ReasonText,
        string Version,
        string Status,
        DateTime CreatedAtUtc,
        DateTime? UpdatedAtUtc);

    // ===== ProcedureProfile =====

    public sealed record OdmNxCreateProcedureProfileRequest(
        string ProcedureProfileId,
        string Name,
        string? Description = null,
        string? RuleSetRef = null,
        string Status = "Draft",
        IReadOnlyList<string>? ProvidedCapabilities = null,
        int? SourcePriority = null);

    public sealed record OdmNxUpdateProcedureProfileRequest(
        string ProcedureProfileId,
        string Name,
        string? Description,
        string? RuleSetRef,
        IReadOnlyList<string>? ProvidedCapabilities = null,
        int? SourcePriority = null);

    public sealed record OdmNxSetProcedureProfileContributionRequest(
        string ProcedureProfileId,
        string ParamName,
        bool IsDefaultProducer = false,
        int? Priority = null,
        IReadOnlyList<string>? RequiredInputs = null,
        bool IsSealed = false,
        bool IsEligibleAsCondition = true);

    public sealed record OdmNxProcedureProfileView(
        string ProcedureProfileId,
        string Name,
        string? Description,
        string? RuleSetRef,
        string Status,
        IReadOnlyList<string> ProvidedCapabilities,
        IReadOnlyList<OdmNxContributionView> ProvidedParameters,
        int? SourcePriority,
        DateTime CreatedAtUtc,
        DateTime? UpdatedAtUtc);

    // ===== Query / Candidates =====

    public sealed record OdmNxPagedResult<T>(
        IReadOnlyList<T> Items,
        int Page,
        int PageSize,
        int TotalCount,
        int TotalPages);

    public sealed record OdmNxCatalogSearchQuery(
        string? Keyword = null,
        string? Status = null,
        int Page = 1,
        int PageSize = 20);

    public sealed record OdmNxPublicationSearchQuery(
        string? Keyword = null,
        string? ScopeType = null,
        string? ScopeKey = null,
        string? Status = null,
        int Page = 1,
        int PageSize = 20);

    // ===== Reference Lookup =====

    public sealed record OdmNxReferenceLookupRequest(
        string ResourceType,
        string Key);

    public sealed record OdmNxReferenceEdgeView(
        string SourceType,
        string SourceKey,
        string Field,
        string? Detail);

    public sealed record OdmNxReferenceUsageView(
        string ResourceType,
        string ResourceKey,
        IReadOnlyList<OdmNxReferenceEdgeView> Usages);

    // ===== Parameter Catalog Usage =====

    public sealed record OdmNxParameterCatalogUsageQuery(
        string? Keyword = null,
        string? Status = null,
        string? Role = null);

    public sealed record OdmNxParameterUsageReferenceView(
        string SourceType,
        string SourceKey,
        string Detail,
        string? Status);

    public sealed record OdmNxParameterRequirementReferenceView(
        string TestItemId,
        string GroupKey,
        string MissingPolicy,
        bool IsRequired,
        object? DefaultValue,
        bool IsSealed,
        bool IsEligibleAsCondition,
        string? SourcePreference);

    public sealed record OdmNxParameterCatalogEntryUsageView(
        string ParamName,
        string ValueType,
        string? Unit,
        int? Precision,
        string DisplayName,
        string? Description,
        string Status,
        IReadOnlyList<string> Roles,
        IReadOnlyList<OdmNxParameterUsageReferenceView> ProducedBy,
        IReadOnlyList<OdmNxParameterUsageReferenceView> ConsumedBy,
        IReadOnlyList<OdmNxParameterRequirementReferenceView> RequiredBy);

    public sealed record OdmNxParameterCatalogUsageView(
        IReadOnlyList<OdmNxParameterCatalogEntryUsageView> Items,
        int TotalCount);

    // ===== Configuration Export =====

    public sealed record OdmNxConfigurationExportView(
        string ExportJson,
        DateTime ExportedAtUtc);
}
