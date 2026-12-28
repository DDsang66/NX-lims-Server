using System.Text.Json;
using OdmNx.Host.Application.Contracts;
using OdmNx.Host.Application.Interfaces;
using OdmNx.Host.Domain.Aggregates.Bindings;
using OdmNx.Host.Domain.Aggregates.Buyers;
using OdmNx.Host.Domain.Aggregates.ParameterScopes;
using OdmNx.Host.Domain.Aggregates.Policies;
using OdmNx.Host.Domain.Aggregates.Publications;
using OdmNx.Host.Domain.Aggregates.TestItems;
using OdmNx.Host.Domain.Enums;
using OdmNx.ParamEngine.Core.Expressions;

namespace OdmNx.Host.Application.Services;

/// <summary>
/// 配置引用反查服务：扫描参数需求、贡献、绑定、买家套餐/策略、发布快照与策略，
/// 返回某资源被引用的结构化边列表，供停用/归档前影响评估。
/// </summary>
public sealed class ConfigurationReferenceQueryService : IConfigurationReferenceQueryService
{
    private readonly ITestItemRepository _testItems;
    private readonly IStandardRepository _standards;
    private readonly IStandardFamilyRepository _standardFamilies;
    private readonly IProcedureProfileRepository _procedureProfiles;
    private readonly IBuyerRepository _buyers;
    private readonly IRuleSetPublicationRepository _publications;
    private readonly ITestItemStandardBindingRepository _bindings;
    private readonly IRequirementPolicyRepository _requirementPolicies;
    private readonly IApplicabilityPolicyRepository _applicabilityPolicies;

    /// <summary>注入配置仓储与策略仓储。</summary>
    public ConfigurationReferenceQueryService(
        ITestItemRepository testItems,
        IStandardRepository standards,
        IStandardFamilyRepository standardFamilies,
        IProcedureProfileRepository procedureProfiles,
        IBuyerRepository buyers,
        IRuleSetPublicationRepository publications,
        ITestItemStandardBindingRepository bindings,
        IRequirementPolicyRepository requirementPolicies,
        IApplicabilityPolicyRepository applicabilityPolicies)
    {
        _testItems = testItems ?? throw new ArgumentNullException(nameof(testItems));
        _standards = standards ?? throw new ArgumentNullException(nameof(standards));
        _standardFamilies = standardFamilies ?? throw new ArgumentNullException(nameof(standardFamilies));
        _procedureProfiles = procedureProfiles ?? throw new ArgumentNullException(nameof(procedureProfiles));
        _buyers = buyers ?? throw new ArgumentNullException(nameof(buyers));
        _publications = publications ?? throw new ArgumentNullException(nameof(publications));
        _bindings = bindings ?? throw new ArgumentNullException(nameof(bindings));
        _requirementPolicies = requirementPolicies ?? throw new ArgumentNullException(nameof(requirementPolicies));
        _applicabilityPolicies = applicabilityPolicies ?? throw new ArgumentNullException(nameof(applicabilityPolicies));
    }

    /// <inheritdoc />
    public async Task<Result<ConfigurationReferenceUsageDto>> FindAsync(
        FindConfigurationReferencesCommand command,
        CancellationToken cancellationToken = default)
    {
        if (command is null)
            return Result<ConfigurationReferenceUsageDto>.Fail(
                HostErrorCodes.InvalidRequest,
                "Reference lookup command is required.");
        if (!Enum.IsDefined(command.ResourceType))
            return Result<ConfigurationReferenceUsageDto>.Fail(
                HostErrorCodes.InvalidRequest,
                $"Reference resource type '{command.ResourceType}' is invalid.");
        if (string.IsNullOrWhiteSpace(command.ResourceKey))
            return Result<ConfigurationReferenceUsageDto>.Fail(
                HostErrorCodes.InvalidRequest,
                "Reference resource key is required.");

        var key = command.ResourceKey.Trim();
        var testItems = await _testItems.ListAsync(cancellationToken);
        var standards = await _standards.ListAsync(cancellationToken);
        var families = await _standardFamilies.ListAsync(cancellationToken);
        var profiles = await _procedureProfiles.ListAsync(cancellationToken);
        var buyers = await _buyers.ListAsync(cancellationToken);
        var bindings = await _bindings.ListAllAsync(cancellationToken);
        var requirementPolicies = await _requirementPolicies.ListAllAsync(cancellationToken);
        var applicabilityPolicies = await _applicabilityPolicies.ListAllAsync(cancellationToken);
        var publications = await _publications.ListAsync(null, null, null, cancellationToken);

        var edges = new List<ConfigurationReferenceEdgeDto>();
        switch (command.ResourceType)
        {
            case ConfigurationReferenceResourceType.Parameter:
                AddParameterReferences(
                    key,
                    testItems,
                    families,
                    standards,
                    profiles,
                    buyers,
                    bindings,
                    applicabilityPolicies,
                    publications,
                    edges);
                break;

            case ConfigurationReferenceResourceType.TestItem:
                AddTestItemReferences(
                    key,
                    bindings,
                    buyers,
                    requirementPolicies,
                    applicabilityPolicies,
                    edges);
                break;

            case ConfigurationReferenceResourceType.Standard:
                AddStandardReferences(
                    key,
                    bindings,
                    buyers,
                    requirementPolicies,
                    applicabilityPolicies,
                    edges);
                break;

            case ConfigurationReferenceResourceType.StandardFamily:
                AddStandardFamilyReferences(
                    key,
                    standards,
                    bindings,
                    buyers,
                    requirementPolicies,
                    applicabilityPolicies,
                    edges);
                break;

            case ConfigurationReferenceResourceType.ProcedureProfile:
                AddScopePolicyReferences(
                    "ProcedureProfile",
                    key,
                    RuleSetScopeType.ProcedureProfile,
                    requirementPolicies,
                    applicabilityPolicies,
                    edges);
                break;

            case ConfigurationReferenceResourceType.Buyer:
                AddBuyerReferences(
                    key,
                    buyers,
                    requirementPolicies,
                    applicabilityPolicies,
                    edges);
                break;

            case ConfigurationReferenceResourceType.RuleSetPublication:
                AddPublicationReferences(
                    key,
                    publications,
                    families,
                    standards,
                    profiles,
                    buyers,
                    bindings,
                    requirementPolicies,
                    edges);
                break;

            case ConfigurationReferenceResourceType.RuleSetReference:
                AddRuleSetReferenceReferences(
                    key,
                    families,
                    standards,
                    profiles,
                    buyers,
                    bindings,
                    edges);
                break;
        }

        var ordered = edges
            .OrderBy(edge => edge.SourceType, StringComparer.OrdinalIgnoreCase)
            .ThenBy(edge => edge.SourceKey, StringComparer.OrdinalIgnoreCase)
            .ThenBy(edge => edge.Field, StringComparer.OrdinalIgnoreCase)
            .ThenBy(edge => edge.Detail, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        return Result<ConfigurationReferenceUsageDto>.Ok(new ConfigurationReferenceUsageDto(
            command.ResourceType.ToString(),
            key,
            ordered));
    }

    private static void AddParameterReferences(
        string paramName,
        IReadOnlyList<TestItem> testItems,
        IReadOnlyList<StandardFamily> families,
        IReadOnlyList<Standard> standards,
        IReadOnlyList<ProcedureProfile> profiles,
        IReadOnlyList<Buyer> buyers,
        IReadOnlyList<TestItemStandardBinding> bindings,
        IReadOnlyList<ApplicabilityPolicy> applicabilityPolicies,
        IReadOnlyList<RuleSetPublication> publications,
        List<ConfigurationReferenceEdgeDto> edges)
    {
        foreach (var testItem in testItems)
        {
            foreach (var group in testItem.RequirementGroups)
            {
                foreach (var requirement in group.Requirements.Where(item =>
                             string.Equals(item.ParamName, paramName, StringComparison.OrdinalIgnoreCase)))
                {
                    edges.Add(new ConfigurationReferenceEdgeDto(
                        "TestItem",
                        testItem.Id.Value,
                        $"RequirementGroups.{group.GroupKey}.{requirement.ParamName}",
                        $"MissingPolicy={requirement.MissingPolicy}"));
                }

                if (ReferencesParameter(group.ActivationConditionJson, paramName))
                {
                    edges.Add(new ConfigurationReferenceEdgeDto(
                        "TestItem",
                        testItem.Id.Value,
                        $"RequirementGroups.{group.GroupKey}.ActivationConditionJson",
                        "Condition references parameter."));
                }
            }
        }

        AddContributionReferences("StandardFamily", families.Select(family => (
            Key: family.Id.Value,
            Contributions: family.ProvidedParameters)), paramName, edges);
        AddContributionReferences("Standard", standards.Select(standard => (
            Key: standard.Id.Value,
            Contributions: standard.ProvidedParameters)), paramName, edges);
        AddContributionReferences("ProcedureProfile", profiles.Select(profile => (
            Key: profile.Id.Value,
            Contributions: profile.ProvidedParameters)), paramName, edges);

        foreach (var binding in bindings)
        {
            foreach (var requirement in binding.ExtraParameterRequirements.Where(item =>
                         string.Equals(item.ParamName, paramName, StringComparison.OrdinalIgnoreCase)))
            {
                edges.Add(new ConfigurationReferenceEdgeDto(
                    "TestItemStandardBinding",
                    binding.Id.ToString(),
                    $"ExtraParameterRequirements.{requirement.ParamName}",
                    $"TestItemId={binding.TestItemId.Value}"));
            }
        }

        foreach (var buyer in buyers)
        {
            foreach (var policy in buyer.ManualPolicies)
            {
                if (policy.TargetParameters.Any(item =>
                        string.Equals(item, paramName, StringComparison.OrdinalIgnoreCase)))
                {
                    edges.Add(new ConfigurationReferenceEdgeDto(
                        "BuyerManualPolicy",
                        $"{buyer.Id.Value}/{policy.PolicyKey}",
                        "TargetParameters",
                        $"PolicyType={policy.PolicyType}"));
                }
            }
        }

        foreach (var policy in applicabilityPolicies)
        {
            if (policy.TargetType == ApplicabilityTargetType.Parameter &&
                string.Equals(policy.TargetKey, paramName, StringComparison.OrdinalIgnoreCase))
            {
                edges.Add(new ConfigurationReferenceEdgeDto(
                    "ApplicabilityPolicy",
                    policy.Id.ToString(),
                    "TargetKey",
                    $"PolicyKey={policy.PolicyKey}; Scope={policy.ScopeType}:{policy.ScopeKey}"));
            }

            if (ReferencesParameter(policy.ConditionJson, paramName))
            {
                edges.Add(new ConfigurationReferenceEdgeDto(
                    "ApplicabilityPolicy",
                    policy.Id.ToString(),
                    "ConditionJson",
                    $"PolicyKey={policy.PolicyKey}; Condition references parameter."));
            }
        }

        foreach (var publication in publications)
        {
            if (!TryDeserializeSnapshot(publication.RuleSetJson, out var snapshot))
                continue;

            foreach (var rule in snapshot!.Rules)
            {
                if (rule.Actions.Any(action =>
                        string.Equals(action.TargetParameter, paramName, StringComparison.OrdinalIgnoreCase)))
                {
                    edges.Add(new ConfigurationReferenceEdgeDto(
                        "RuleSetPublication",
                        publication.Reference,
                        "Actions.TargetParameter",
                        $"RuleId={rule.RuleId}"));
                }

                if (ConditionReferencesParameter(rule.Condition, paramName))
                {
                    edges.Add(new ConfigurationReferenceEdgeDto(
                        "RuleSetPublication",
                        publication.Reference,
                        "Condition",
                        $"RuleId={rule.RuleId}"));
                }
            }
        }
    }

    private static void AddContributionReferences(
        string sourceType,
        IEnumerable<(string Key, IReadOnlyList<StandardParameterContribution> Contributions)> sources,
        string paramName,
        List<ConfigurationReferenceEdgeDto> edges)
    {
        foreach (var source in sources)
        {
            foreach (var contribution in source.Contributions)
            {
                if (string.Equals(contribution.ParamName, paramName, StringComparison.OrdinalIgnoreCase))
                {
                    edges.Add(new ConfigurationReferenceEdgeDto(
                        sourceType,
                        source.Key,
                        $"ProvidedParameters.{contribution.ParamName}.ParamName",
                        $"Priority={contribution.Priority}; IsDefaultProducer={contribution.IsDefaultProducer}"));
                }

                if (contribution.RequiredInputs.Any(input =>
                        string.Equals(input, paramName, StringComparison.OrdinalIgnoreCase)))
                {
                    edges.Add(new ConfigurationReferenceEdgeDto(
                        sourceType,
                        source.Key,
                        $"ProvidedParameters.{contribution.ParamName}.RequiredInputs",
                        "Required input dependency."));
                }
            }
        }
    }

    private static void AddTestItemReferences(
        string testItemId,
        IReadOnlyList<TestItemStandardBinding> bindings,
        IReadOnlyList<Buyer> buyers,
        IReadOnlyList<RequirementPolicy> requirementPolicies,
        IReadOnlyList<ApplicabilityPolicy> applicabilityPolicies,
        List<ConfigurationReferenceEdgeDto> edges)
    {
        foreach (var binding in bindings.Where(item =>
                     string.Equals(item.TestItemId.Value, testItemId, StringComparison.OrdinalIgnoreCase)))
        {
            edges.Add(new ConfigurationReferenceEdgeDto(
                "TestItemStandardBinding",
                binding.Id.ToString(),
                "TestItemId",
                BindingTargetDetail(binding.StandardId?.Value, binding.StandardFamilyId?.Value)));
        }

        foreach (var buyer in buyers)
        {
            foreach (var package in buyer.Packages)
            {
                foreach (var line in package.Lines.Where(item =>
                             item.TestItemId is not null &&
                             string.Equals(item.TestItemId.Value, testItemId, StringComparison.OrdinalIgnoreCase)))
                {
                    edges.Add(new ConfigurationReferenceEdgeDto(
                        "BuyerPackageLine",
                        $"{buyer.Id.Value}/{package.PackageId.Value}/{line.LineId.Value}",
                        "TestItemId"));
                }
            }
        }

        AddScopePolicyReferences(
            "TestItem",
            testItemId,
            RuleSetScopeType.TestItem,
            requirementPolicies,
            applicabilityPolicies,
            edges);
        AddTargetPolicyReferences(
            "TestItem",
            testItemId,
            ApplicabilityTargetType.TestItem,
            applicabilityPolicies,
            edges);

        // TestItemStandardBinding 作用域 key 形如 "{testItemId}:{standard|family}"。
        foreach (var prefix in new[] { $"{testItemId}:" })
        {
            foreach (var policy in requirementPolicies.Where(item =>
                         item.ScopeType == RuleSetScopeType.TestItemStandardBinding &&
                         item.ScopeKey.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)))
            {
                edges.Add(new ConfigurationReferenceEdgeDto(
                    "RequirementPolicy",
                    policy.Id.ToString(),
                    "ScopeKey",
                    $"PolicyKey={policy.PolicyKey}; Scope={policy.ScopeType}:{policy.ScopeKey}"));
            }

            foreach (var policy in applicabilityPolicies.Where(item =>
                         item.ScopeType == RuleSetScopeType.TestItemStandardBinding &&
                         item.ScopeKey.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)))
            {
                edges.Add(new ConfigurationReferenceEdgeDto(
                    "ApplicabilityPolicy",
                    policy.Id.ToString(),
                    "ScopeKey",
                    $"PolicyKey={policy.PolicyKey}; Scope={policy.ScopeType}:{policy.ScopeKey}"));
            }
        }
    }

    private static void AddStandardReferences(
        string standardId,
        IReadOnlyList<TestItemStandardBinding> bindings,
        IReadOnlyList<Buyer> buyers,
        IReadOnlyList<RequirementPolicy> requirementPolicies,
        IReadOnlyList<ApplicabilityPolicy> applicabilityPolicies,
        List<ConfigurationReferenceEdgeDto> edges)
    {
        foreach (var binding in bindings.Where(item =>
                     item.StandardId is not null &&
                     string.Equals(item.StandardId.Value, standardId, StringComparison.OrdinalIgnoreCase)))
        {
            edges.Add(new ConfigurationReferenceEdgeDto(
                "TestItemStandardBinding",
                binding.Id.ToString(),
                "StandardId",
                $"TestItemId={binding.TestItemId.Value}"));
        }

        foreach (var buyer in buyers)
        {
            foreach (var package in buyer.Packages)
            {
                foreach (var line in package.Lines.Where(item =>
                             item.StandardId is not null &&
                             string.Equals(item.StandardId.Value, standardId, StringComparison.OrdinalIgnoreCase)))
                {
                    edges.Add(new ConfigurationReferenceEdgeDto(
                        "BuyerPackageLine",
                        $"{buyer.Id.Value}/{package.PackageId.Value}/{line.LineId.Value}",
                        "StandardId"));
                }
            }
        }

        AddScopePolicyReferences(
            "Standard",
            standardId,
            RuleSetScopeType.Standard,
            requirementPolicies,
            applicabilityPolicies,
            edges);
        AddTargetPolicyReferences(
            "Standard",
            standardId,
            ApplicabilityTargetType.Standard,
            applicabilityPolicies,
            edges);

        foreach (var policy in requirementPolicies.Where(item =>
                     item.ScopeType == RuleSetScopeType.TestItemStandardBinding &&
                     ScopeKeyEndsWith(item.ScopeKey, standardId)))
        {
            edges.Add(new ConfigurationReferenceEdgeDto(
                "RequirementPolicy",
                policy.Id.ToString(),
                "ScopeKey",
                $"PolicyKey={policy.PolicyKey}; Scope={policy.ScopeType}:{policy.ScopeKey}"));
        }

        foreach (var policy in applicabilityPolicies.Where(item =>
                     item.ScopeType == RuleSetScopeType.TestItemStandardBinding &&
                     ScopeKeyEndsWith(item.ScopeKey, standardId)))
        {
            edges.Add(new ConfigurationReferenceEdgeDto(
                "ApplicabilityPolicy",
                policy.Id.ToString(),
                "ScopeKey",
                $"PolicyKey={policy.PolicyKey}; Scope={policy.ScopeType}:{policy.ScopeKey}"));
        }
    }

    private static void AddStandardFamilyReferences(
        string familyId,
        IReadOnlyList<Standard> standards,
        IReadOnlyList<TestItemStandardBinding> bindings,
        IReadOnlyList<Buyer> buyers,
        IReadOnlyList<RequirementPolicy> requirementPolicies,
        IReadOnlyList<ApplicabilityPolicy> applicabilityPolicies,
        List<ConfigurationReferenceEdgeDto> edges)
    {
        foreach (var standard in standards.Where(item =>
                     item.FamilyId is not null &&
                     string.Equals(item.FamilyId.Value, familyId, StringComparison.OrdinalIgnoreCase)))
        {
            edges.Add(new ConfigurationReferenceEdgeDto(
                "Standard",
                standard.Id.Value,
                "FamilyId"));
        }

        foreach (var binding in bindings.Where(item =>
                     item.StandardFamilyId is not null &&
                     string.Equals(item.StandardFamilyId.Value, familyId, StringComparison.OrdinalIgnoreCase)))
        {
            edges.Add(new ConfigurationReferenceEdgeDto(
                "TestItemStandardBinding",
                binding.Id.ToString(),
                "StandardFamilyId",
                $"TestItemId={binding.TestItemId.Value}"));
        }

        foreach (var buyer in buyers)
        {
            foreach (var package in buyer.Packages)
            {
                foreach (var line in package.Lines.Where(item =>
                             item.StandardFamilyId is not null &&
                             string.Equals(item.StandardFamilyId.Value, familyId, StringComparison.OrdinalIgnoreCase)))
                {
                    edges.Add(new ConfigurationReferenceEdgeDto(
                        "BuyerPackageLine",
                        $"{buyer.Id.Value}/{package.PackageId.Value}/{line.LineId.Value}",
                        "StandardFamilyId"));
                }
            }
        }

        AddScopePolicyReferences(
            "StandardFamily",
            familyId,
            RuleSetScopeType.StandardFamily,
            requirementPolicies,
            applicabilityPolicies,
            edges);

        foreach (var policy in requirementPolicies.Where(item =>
                     item.ScopeType == RuleSetScopeType.TestItemStandardBinding &&
                     ScopeKeyEndsWith(item.ScopeKey, familyId)))
        {
            edges.Add(new ConfigurationReferenceEdgeDto(
                "RequirementPolicy",
                policy.Id.ToString(),
                "ScopeKey",
                $"PolicyKey={policy.PolicyKey}; Scope={policy.ScopeType}:{policy.ScopeKey}"));
        }

        foreach (var policy in applicabilityPolicies.Where(item =>
                     item.ScopeType == RuleSetScopeType.TestItemStandardBinding &&
                     ScopeKeyEndsWith(item.ScopeKey, familyId)))
        {
            edges.Add(new ConfigurationReferenceEdgeDto(
                "ApplicabilityPolicy",
                policy.Id.ToString(),
                "ScopeKey",
                $"PolicyKey={policy.PolicyKey}; Scope={policy.ScopeType}:{policy.ScopeKey}"));
        }
    }

    private static void AddBuyerReferences(
        string buyerId,
        IReadOnlyList<Buyer> buyers,
        IReadOnlyList<RequirementPolicy> requirementPolicies,
        IReadOnlyList<ApplicabilityPolicy> applicabilityPolicies,
        List<ConfigurationReferenceEdgeDto> edges)
    {
        AddScopePolicyReferences(
            "Buyer",
            buyerId,
            RuleSetScopeType.Buyer,
            requirementPolicies,
            applicabilityPolicies,
            edges);

        var buyer = buyers.FirstOrDefault(item =>
            string.Equals(item.Id.Value, buyerId, StringComparison.OrdinalIgnoreCase));
        if (buyer is null)
            return;

        var packagePrefixes = buyer.Packages
            .Select(package => $"{package.PackageId.Value}:")
            .ToArray();
        foreach (var prefix in packagePrefixes)
        {
            foreach (var policy in requirementPolicies.Where(item =>
                         item.ScopeType == RuleSetScopeType.BuyerPackageItem &&
                         item.ScopeKey.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)))
            {
                edges.Add(new ConfigurationReferenceEdgeDto(
                    "RequirementPolicy",
                    policy.Id.ToString(),
                    "ScopeKey",
                    $"PolicyKey={policy.PolicyKey}; Scope={policy.ScopeType}:{policy.ScopeKey}"));
            }

            foreach (var policy in applicabilityPolicies.Where(item =>
                         item.ScopeType == RuleSetScopeType.BuyerPackageItem &&
                         item.ScopeKey.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)))
            {
                edges.Add(new ConfigurationReferenceEdgeDto(
                    "ApplicabilityPolicy",
                    policy.Id.ToString(),
                    "ScopeKey",
                    $"PolicyKey={policy.PolicyKey}; Scope={policy.ScopeType}:{policy.ScopeKey}"));
            }
        }
    }

    private static void AddPublicationReferences(
        string key,
        IReadOnlyList<RuleSetPublication> publications,
        IReadOnlyList<StandardFamily> families,
        IReadOnlyList<Standard> standards,
        IReadOnlyList<ProcedureProfile> profiles,
        IReadOnlyList<Buyer> buyers,
        IReadOnlyList<TestItemStandardBinding> bindings,
        IReadOnlyList<RequirementPolicy> requirementPolicies,
        List<ConfigurationReferenceEdgeDto> edges)
    {
        var publication = Guid.TryParse(key, out var id)
            ? publications.FirstOrDefault(item => item.Id == id)
            : publications.FirstOrDefault(item =>
                string.Equals(item.Reference, key, StringComparison.OrdinalIgnoreCase));
        if (publication is null)
            return;

        foreach (var policy in requirementPolicies.Where(item => item.RuleSetPublicationId == publication.Id))
        {
            edges.Add(new ConfigurationReferenceEdgeDto(
                "RequirementPolicy",
                policy.Id.ToString(),
                "RuleSetPublicationId",
                $"PolicyKey={policy.PolicyKey}; Scope={policy.ScopeType}:{policy.ScopeKey}"));
        }

        AddRuleSetReferenceReferences(
            publication.Reference,
            families,
            standards,
            profiles,
            buyers,
            bindings,
            edges);
    }

    private static void AddRuleSetReferenceReferences(
        string reference,
        IReadOnlyList<StandardFamily> families,
        IReadOnlyList<Standard> standards,
        IReadOnlyList<ProcedureProfile> profiles,
        IReadOnlyList<Buyer> buyers,
        IReadOnlyList<TestItemStandardBinding> bindings,
        List<ConfigurationReferenceEdgeDto> edges)
    {
        foreach (var family in families.Where(item =>
                     string.Equals(item.RuleSetRef, reference, StringComparison.OrdinalIgnoreCase)))
        {
            edges.Add(new ConfigurationReferenceEdgeDto("StandardFamily", family.Id.Value, "RuleSetRef"));
        }

        foreach (var standard in standards.Where(item =>
                     string.Equals(item.RuleSetRef, reference, StringComparison.OrdinalIgnoreCase)))
        {
            edges.Add(new ConfigurationReferenceEdgeDto("Standard", standard.Id.Value, "RuleSetRef"));
        }

        foreach (var profile in profiles.Where(item =>
                     string.Equals(item.RuleSetRef, reference, StringComparison.OrdinalIgnoreCase)))
        {
            edges.Add(new ConfigurationReferenceEdgeDto("ProcedureProfile", profile.Id.Value, "RuleSetRef"));
        }

        foreach (var binding in bindings.Where(item =>
                     string.Equals(item.SupplementRuleSetRef, reference, StringComparison.OrdinalIgnoreCase)))
        {
            edges.Add(new ConfigurationReferenceEdgeDto(
                "TestItemStandardBinding",
                binding.Id.ToString(),
                "SupplementRuleSetRef",
                $"TestItemId={binding.TestItemId.Value}"));
        }

        foreach (var buyer in buyers)
        {
            foreach (var package in buyer.Packages)
            {
                foreach (var line in package.Lines.Where(item =>
                             string.Equals(item.RuleSetRef, reference, StringComparison.OrdinalIgnoreCase)))
                {
                    edges.Add(new ConfigurationReferenceEdgeDto(
                        "BuyerPackageLine",
                        $"{buyer.Id.Value}/{package.PackageId.Value}/{line.LineId.Value}",
                        "RuleSetRef"));
                }
            }

            foreach (var policy in buyer.ManualPolicies.Where(item =>
                         string.Equals(item.RuleSetRef, reference, StringComparison.OrdinalIgnoreCase)))
            {
                edges.Add(new ConfigurationReferenceEdgeDto(
                    "BuyerManualPolicy",
                    $"{buyer.Id.Value}/{policy.PolicyKey}",
                    "RuleSetRef",
                    $"PolicyType={policy.PolicyType}"));
            }
        }
    }

    private static void AddScopePolicyReferences(
        string sourceType,
        string key,
        RuleSetScopeType scopeType,
        IReadOnlyList<RequirementPolicy> requirementPolicies,
        IReadOnlyList<ApplicabilityPolicy> applicabilityPolicies,
        List<ConfigurationReferenceEdgeDto> edges)
    {
        foreach (var policy in requirementPolicies.Where(item =>
                     item.ScopeType == scopeType &&
                     string.Equals(item.ScopeKey, key, StringComparison.OrdinalIgnoreCase)))
        {
            edges.Add(new ConfigurationReferenceEdgeDto(
                "RequirementPolicy",
                policy.Id.ToString(),
                "ScopeKey",
                $"PolicyKey={policy.PolicyKey}; Scope={policy.ScopeType}:{policy.ScopeKey}"));
        }

        foreach (var policy in applicabilityPolicies.Where(item =>
                     item.ScopeType == scopeType &&
                     string.Equals(item.ScopeKey, key, StringComparison.OrdinalIgnoreCase)))
        {
            edges.Add(new ConfigurationReferenceEdgeDto(
                "ApplicabilityPolicy",
                policy.Id.ToString(),
                "ScopeKey",
                $"PolicyKey={policy.PolicyKey}; Scope={policy.ScopeType}:{policy.ScopeKey}"));
        }
    }

    private static void AddTargetPolicyReferences(
        string sourceType,
        string key,
        ApplicabilityTargetType targetType,
        IReadOnlyList<ApplicabilityPolicy> applicabilityPolicies,
        List<ConfigurationReferenceEdgeDto> edges)
    {
        foreach (var policy in applicabilityPolicies.Where(item =>
                     item.TargetType == targetType &&
                     string.Equals(item.TargetKey, key, StringComparison.OrdinalIgnoreCase)))
        {
            edges.Add(new ConfigurationReferenceEdgeDto(
                "ApplicabilityPolicy",
                policy.Id.ToString(),
                "TargetKey",
                $"PolicyKey={policy.PolicyKey}; Scope={policy.ScopeType}:{policy.ScopeKey}"));
        }
    }

    private static string BindingTargetDetail(string? standardId, string? familyId)
        => standardId is not null ? $"StandardId={standardId}" : $"StandardFamilyId={familyId}";

    private static bool ScopeKeyEndsWith(string scopeKey, string key)
        => scopeKey.EndsWith($":{key}", StringComparison.OrdinalIgnoreCase);

    private static bool ReferencesParameter(string? conditionJson, string paramName)
    {
        if (string.IsNullOrWhiteSpace(conditionJson))
            return false;
        try
        {
            var node = JsonSerializer.Deserialize<ConditionNode>(conditionJson, CoreRuleSetJson.Options);
            return node is not null && ConditionReferencesParameter(node, paramName);
        }
        catch (JsonException)
        {
            return false;
        }
        catch (NotSupportedException)
        {
            return false;
        }
    }

    private static bool TryDeserializeSnapshot(string ruleSetJson, out OdmNx.ParamEngine.Core.Evaluation.RuleSetSnapshot? snapshot)
    {
        if (!CoreRuleSetJson.TryDeserializeRuleSet(ruleSetJson, out snapshot, out _))
        {
            snapshot = null;
            return false;
        }

        return snapshot is not null;
    }

    private static bool ConditionReferencesParameter(ConditionNode node, string paramName)
    {
        var fields = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        CollectConditionFields(node, new HashSet<string>(StringComparer.OrdinalIgnoreCase), fields);
        return fields.Contains(paramName);
    }

    private static void CollectConditionFields(
        ConditionNode? node,
        HashSet<string> locals,
        HashSet<string> fields)
    {
        switch (node)
        {
            case null:
                return;
            case AndNode and:
                foreach (var child in and.Children)
                    CollectConditionFields(child, locals, fields);
                return;
            case OrNode or:
                foreach (var child in or.Children)
                    CollectConditionFields(child, locals, fields);
                return;
            case NotNode not:
                CollectConditionFields(not.Child, locals, fields);
                return;
            case ComparisonNode comparison:
                CollectValueFields(comparison.Left, locals, fields);
                CollectValueFields(comparison.Right, locals, fields);
                return;
            case InNode @in:
                CollectValueFields(@in.Value, locals, fields);
                foreach (var value in @in.Values)
                    CollectValueFields(value, locals, fields);
                return;
            case ExistsNode exists:
                CollectValueFields(exists.Value, locals, fields);
                return;
            case IsMissingNode missing:
                CollectValueFields(missing.Value, locals, fields);
                return;
            case IsNullNode isNull:
                CollectValueFields(isNull.Value, locals, fields);
                return;
            case IsEmptyNode isEmpty:
                CollectValueFields(isEmpty.Value, locals, fields);
                return;
            case AnyNode any:
                CollectValueFields(any.Collection, locals, fields);
                CollectConditionFields(any.Predicate, WithLocal(locals, any.ItemVariable), fields);
                return;
            case AllNode all:
                CollectValueFields(all.Collection, locals, fields);
                CollectConditionFields(all.Predicate, WithLocal(locals, all.ItemVariable), fields);
                return;
            case BetweenNode between:
                CollectValueFields(between.Value, locals, fields);
                CollectValueFields(between.Lower, locals, fields);
                CollectValueFields(between.Upper, locals, fields);
                return;
            case LetNode let:
                CollectValueFields(let.Value, locals, fields);
                CollectConditionFields(let.Body, WithLocal(locals, let.Name), fields);
                return;
        }
    }

    private static void CollectValueFields(
        ValueExpression? expression,
        HashSet<string> locals,
        HashSet<string> fields)
    {
        switch (expression)
        {
            case null:
            case LiteralExpression:
            case VariableExpression:
                return;
            case FieldExpression field:
                var root = field.Path.Split('.', 2)[0];
                if (!locals.Contains(root))
                    fields.Add(root);
                return;
            case FunctionExpression function:
                foreach (var argument in function.Arguments)
                    CollectValueFields(argument, locals, fields);
                return;
            case ArithmeticExpression arithmetic:
                CollectValueFields(arithmetic.Left, locals, fields);
                CollectValueFields(arithmetic.Right, locals, fields);
                return;
            case UnaryExpression unary:
                CollectValueFields(unary.Operand, locals, fields);
                return;
            case CountExpression count:
                CollectValueFields(count.Collection, locals, fields);
                if (count.Predicate is not null)
                    CollectConditionFields(count.Predicate, WithLocal(locals, count.ItemVariable), fields);
                return;
            case IfExpression ifExpression:
                CollectConditionFields(ifExpression.Condition, locals, fields);
                CollectValueFields(ifExpression.Then, locals, fields);
                CollectValueFields(ifExpression.Else, locals, fields);
                return;
            case LetExpression let:
                CollectValueFields(let.Value, locals, fields);
                CollectValueFields(let.Body, WithLocal(locals, let.Name), fields);
                return;
            case IndexExpression index:
                CollectValueFields(index.Collection, locals, fields);
                CollectValueFields(index.Index, locals, fields);
                return;
            case ListExpression list:
                foreach (var item in list.Items)
                    CollectValueFields(item, locals, fields);
                return;
            case MapExpression map:
                CollectValueFields(map.Collection, locals, fields);
                CollectValueFields(map.Body, WithLocal(locals, map.ItemVariable), fields);
                return;
            case FilterExpression filter:
                CollectValueFields(filter.Collection, locals, fields);
                CollectConditionFields(filter.Predicate, WithLocal(locals, filter.ItemVariable), fields);
                return;
            case SwitchExpression @switch:
                CollectValueFields(@switch.Discriminant, locals, fields);
                foreach (var @case in @switch.Cases)
                {
                    CollectValueFields(@case.When, locals, fields);
                    CollectValueFields(@case.Then, locals, fields);
                }

                CollectValueFields(@switch.Default, locals, fields);
                return;
        }
    }

    private static HashSet<string> WithLocal(HashSet<string> locals, string name)
    {
        var next = new HashSet<string>(locals, StringComparer.OrdinalIgnoreCase) { name };
        return next;
    }
}
