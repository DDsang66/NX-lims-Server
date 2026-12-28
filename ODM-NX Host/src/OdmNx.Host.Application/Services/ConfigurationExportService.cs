using OdmNx.Host.Application.Contracts;
using OdmNx.Host.Application.Interfaces;
using OdmNx.Host.Domain.Aggregates.Bindings;
using OdmNx.Host.Domain.Aggregates.Buyers;
using OdmNx.Host.Domain.Aggregates.ParameterScopes;
using OdmNx.Host.Domain.Aggregates.Policies;
using OdmNx.Host.Domain.Aggregates.Publications;
using OdmNx.Host.Domain.Aggregates.TestItems;

namespace OdmNx.Host.Application.Services;

/// <summary>Host 配置全量导出服务：把全部配置聚合映射为中性可读 JSON 包。</summary>
public sealed class ConfigurationExportService : IConfigurationExportService
{
    private readonly IParamDefinitionRepository _paramDefinitions;
    private readonly ITestItemRepository _testItems;
    private readonly IStandardFamilyRepository _standardFamilies;
    private readonly IStandardRepository _standards;
    private readonly IProcedureProfileRepository _procedureProfiles;
    private readonly IBuyerRepository _buyers;
    private readonly ITestItemStandardBindingRepository _bindings;
    private readonly IRequirementPolicyRepository _requirementPolicies;
    private readonly IApplicabilityPolicyRepository _applicabilityPolicies;
    private readonly IRuleSetPublicationRepository _publications;
    private readonly IRuleSetAuthoringDocumentRepository _authoringDocuments;
    private readonly IClock _clock;

    public ConfigurationExportService(
        IParamDefinitionRepository paramDefinitions,
        ITestItemRepository testItems,
        IStandardFamilyRepository standardFamilies,
        IStandardRepository standards,
        IProcedureProfileRepository procedureProfiles,
        IBuyerRepository buyers,
        ITestItemStandardBindingRepository bindings,
        IRequirementPolicyRepository requirementPolicies,
        IApplicabilityPolicyRepository applicabilityPolicies,
        IRuleSetPublicationRepository publications,
        IRuleSetAuthoringDocumentRepository authoringDocuments,
        IClock clock)
    {
        _paramDefinitions = paramDefinitions ?? throw new ArgumentNullException(nameof(paramDefinitions));
        _testItems = testItems ?? throw new ArgumentNullException(nameof(testItems));
        _standardFamilies = standardFamilies ?? throw new ArgumentNullException(nameof(standardFamilies));
        _standards = standards ?? throw new ArgumentNullException(nameof(standards));
        _procedureProfiles = procedureProfiles ?? throw new ArgumentNullException(nameof(procedureProfiles));
        _buyers = buyers ?? throw new ArgumentNullException(nameof(buyers));
        _bindings = bindings ?? throw new ArgumentNullException(nameof(bindings));
        _requirementPolicies = requirementPolicies ?? throw new ArgumentNullException(nameof(requirementPolicies));
        _applicabilityPolicies = applicabilityPolicies ?? throw new ArgumentNullException(nameof(applicabilityPolicies));
        _publications = publications ?? throw new ArgumentNullException(nameof(publications));
        _authoringDocuments = authoringDocuments ?? throw new ArgumentNullException(nameof(authoringDocuments));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
    }

    /// <inheritdoc />
    public async Task<Result<ConfigurationExportBundle>> ExportAsync(CancellationToken cancellationToken = default)
    {
        var paramDefinitions = await _paramDefinitions.ListAsync(cancellationToken);
        var testItems = await _testItems.ListAsync(cancellationToken);
        var families = await _standardFamilies.ListAsync(cancellationToken);
        var standards = await _standards.ListAsync(cancellationToken);
        var profiles = await _procedureProfiles.ListAsync(cancellationToken);
        var buyers = await _buyers.ListAsync(cancellationToken);
        var bindings = await _bindings.ListAllAsync(cancellationToken);
        var requirementPolicies = await _requirementPolicies.ListAllAsync(cancellationToken);
        var applicabilityPolicies = await _applicabilityPolicies.ListAllAsync(cancellationToken);
        var publications = await _publications.ListAsync(null, null, null, cancellationToken);

        var exportPublications = new List<ExportRuleSetPublication>();
        foreach (var publication in publications)
        {
            var document = await _authoringDocuments.GetByPublicationIdAsync(publication.Id, cancellationToken);
            exportPublications.Add(MapPublication(publication, document));
        }

        return Result<ConfigurationExportBundle>.Ok(new ConfigurationExportBundle
        {
            ExportVersion = "1.0",
            ExportedAtUtc = DateTime.SpecifyKind(_clock.UtcNow, DateTimeKind.Utc),
            ParamDefinitions = paramDefinitions.Select(MapParamDefinition).ToArray(),
            TestItems = testItems.Select(MapTestItem).ToArray(),
            StandardFamilies = families.Select(MapFamily).ToArray(),
            Standards = standards.Select(MapStandard).ToArray(),
            ProcedureProfiles = profiles.Select(MapProfile).ToArray(),
            Buyers = buyers.Select(MapBuyer).ToArray(),
            Bindings = bindings.Select(MapBinding).ToArray(),
            RequirementPolicies = requirementPolicies.Select(MapRequirementPolicy).ToArray(),
            ApplicabilityPolicies = applicabilityPolicies.Select(MapApplicabilityPolicy).ToArray(),
            RuleSetPublications = exportPublications.ToArray()
        });
    }

    private static ImportParamDefinition MapParamDefinition(Domain.Aggregates.ParamDefinitions.ParamDefinition entity)
        => new(
            entity.ParamName,
            entity.ValueType,
            entity.DisplayName,
            entity.Description,
            entity.Unit,
            entity.Precision,
            entity.AllowedValues,
            entity.Status);

    private static ImportTestItem MapTestItem(TestItem entity)
        => new(
            entity.Id.Value,
            entity.NameEn,
            entity.NameChn,
            entity.Description,
            entity.Group,
            entity.IsFeasible,
            entity.Status,
            entity.RequirementGroups.Select(group => new ImportRequirementGroup(
                group.GroupKey,
                group.DisplayName,
                group.Role,
                group.ActivationConditionJson,
                group.RequiredCapabilities,
                group.Requirements.Select(MapRequirement).ToArray())).ToArray());

    private static ImportTestItemRequirement MapRequirement(TestItemParameterRequirement requirement)
        => new(
            requirement.ParamName,
            requirement.IsRequired,
            requirement.MissingPolicy,
            requirement.DefaultValue,
            requirement.SourcePreference,
            requirement.IsSealed,
            requirement.SourcePrecedence.Count > 0 ? requirement.SourcePrecedence : null,
            requirement.IsEligibleAsCondition);

    private static ImportStandardFamily MapFamily(StandardFamily entity)
        => new(
            entity.Id.Value,
            entity.Name,
            entity.Description,
            entity.RuleSetRef,
            entity.Status,
            entity.ProvidedCapabilities,
            entity.SourcePriority,
            entity.ProvidedParameters.Select(MapContribution).ToArray());

    private static ImportStandard MapStandard(Standard entity)
        => new(
            entity.Id.Value,
            entity.Name,
            entity.Code.Value,
            entity.FamilyId?.Value,
            entity.Description,
            entity.RuleSetRef,
            entity.Status,
            entity.ProvidedCapabilities,
            entity.SourcePriority,
            entity.ProvidedParameters.Select(MapContribution).ToArray());

    private static ExportProcedureProfile MapProfile(ProcedureProfile entity)
        => new(
            entity.Id.Value,
            entity.Name,
            entity.Description,
            entity.RuleSetRef,
            entity.Status,
            entity.ProvidedCapabilities,
            entity.SourcePriority,
            entity.ProvidedParameters.Select(MapContribution).ToArray());

    private static ImportParameterContribution MapContribution(StandardParameterContribution entity)
        => new(
            entity.ParamName,
            entity.IsDefaultProducer,
            entity.Priority,
            entity.RequiredInputs,
            entity.IsSealed,
            entity.IsEligibleAsCondition);

    private static ImportBuyer MapBuyer(Buyer entity)
        => new(
            entity.Id.Value,
            entity.Name,
            entity.Description,
            entity.Status,
            entity.DefaultPackageSelectionPolicy,
            entity.Packages.Select(package => new ImportBuyerPackage(
                package.PackageId.Value,
                package.MenuName,
                package.PackageCode,
                package.Version,
                package.Status,
                package.Lines.Select(line => new ImportPackageLine(
                    line.LineId.Value,
                    line.TestItemId?.Value,
                    line.StandardFamilyId?.Value,
                    line.StandardId?.Value,
                    line.RuleSetRef,
                    line.Priority,
                    line.IsDefault,
                    line.Description)).ToArray())).ToArray(),
            entity.ManualPolicies.Select(policy => new ImportBuyerManualPolicy(
                policy.PolicyKey,
                policy.PolicyType,
                policy.RuleSetRef,
                policy.TargetScope,
                policy.TargetParameters.Count > 0 ? policy.TargetParameters : null,
                policy.IsEnabled)).ToArray());

    private static ExportBinding MapBinding(TestItemStandardBinding entity)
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
            entity.ExtraParameterRequirements.Select(MapRequirement).ToArray(),
            entity.CapabilityBindings.Select(binding => new ExportCapabilityBinding(
                binding.Capability,
                binding.ProviderReference)).ToArray());

    private static ExportRequirementPolicy MapRequirementPolicy(RequirementPolicy entity)
        => new(
            entity.PolicyKey,
            entity.ScopeType,
            entity.ScopeKey,
            entity.RuleSetPublicationId,
            entity.IsEnabled,
            entity.Status);

    private static ExportApplicabilityPolicy MapApplicabilityPolicy(ApplicabilityPolicy entity)
        => new(
            entity.PolicyKey,
            entity.ScopeType,
            entity.ScopeKey,
            entity.TargetType,
            entity.TargetKey,
            entity.ConditionJson,
            entity.Outcome,
            entity.ReasonCode,
            entity.ReasonText,
            entity.Version,
            entity.Status);

    private static ExportRuleSetPublication MapPublication(
        RuleSetPublication publication,
        Domain.Aggregates.Authoring.RuleSetAuthoringDocument? document)
        => new(
            publication.Id,
            publication.Reference,
            publication.ScopeType,
            publication.ScopeKey,
            publication.Version,
            publication.SchemaVersion,
            publication.ContentHash,
            publication.Status,
            publication.RuleSetJson,
            publication.PublishedAtUtc,
            publication.PublishedBy,
            publication.ActivatedAtUtc,
            publication.ActivatedBy,
            document is null
                ? null
                : new ExportAuthoringSource(
                    document.Format,
                    document.SourceText,
                    document.TemplateText,
                    document.SourceSchemaVersion,
                    document.CompilerVersion));
}
