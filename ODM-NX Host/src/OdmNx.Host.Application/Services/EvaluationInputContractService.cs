using System.Text.Json;
using OdmNx.Host.Application.Contracts;
using OdmNx.Host.Application.Exchange;
using OdmNx.Host.Application.Interfaces;
using OdmNx.Host.Application.Orchestration;
using OdmNx.Host.Domain.Aggregates.Bindings;
using OdmNx.Host.Domain.Aggregates.Buyers;
using OdmNx.Host.Domain.Aggregates.ParameterScopes;
using OdmNx.Host.Domain.Aggregates.ParamDefinitions;
using OdmNx.Host.Domain.Aggregates.Publications;
using OdmNx.Host.Domain.Aggregates.TestItems;
using OdmNx.Host.Domain.Enums;
using OdmNx.Host.Domain.Primitives;
using OdmNx.Host.Domain.ValueObjects;
using OdmNx.ParamEngine.Core.Expressions;

namespace OdmNx.Host.Application.Services;

/// <summary>
/// 计算输入契约服务：只读分析 Host 配置与相关规则集 AST，导出外部调用所需的 Condition Context 字段描述。
/// 该服务只导出元数据，不执行规则，也不对运行期 Inputs 做强制完整性校验。
/// </summary>
public sealed class EvaluationInputContractService : IEvaluationInputContractService
{
    private readonly ITestItemRepository _testItems;
    private readonly IStandardRepository _standards;
    private readonly IStandardFamilyRepository _standardFamilies;
    private readonly IBuyerRepository _buyers;
    private readonly ITestItemStandardBindingRepository _bindings;
    private readonly IRuleSetPublicationRepository _publications;
    private readonly IRequirementPolicyRepository _requirementPolicies;
    private readonly IApplicabilityPolicyRepository _applicabilityPolicies;
    private readonly IParamDefinitionRepository _paramDefinitions;
    private readonly ICapabilityProviderCatalog _capabilityProviders;

    /// <summary>注入配置仓储、规则发布仓储、参数定义仓储与能力提供者目录。</summary>
    public EvaluationInputContractService(
        ITestItemRepository testItems,
        IStandardRepository standards,
        IStandardFamilyRepository standardFamilies,
        IBuyerRepository buyers,
        ITestItemStandardBindingRepository bindings,
        IRuleSetPublicationRepository publications,
        IRequirementPolicyRepository requirementPolicies,
        IApplicabilityPolicyRepository applicabilityPolicies,
        IParamDefinitionRepository paramDefinitions,
        ICapabilityProviderCatalog capabilityProviders)
    {
        _testItems = testItems ?? throw new ArgumentNullException(nameof(testItems));
        _standards = standards ?? throw new ArgumentNullException(nameof(standards));
        _standardFamilies = standardFamilies ?? throw new ArgumentNullException(nameof(standardFamilies));
        _buyers = buyers ?? throw new ArgumentNullException(nameof(buyers));
        _bindings = bindings ?? throw new ArgumentNullException(nameof(bindings));
        _publications = publications ?? throw new ArgumentNullException(nameof(publications));
        _requirementPolicies = requirementPolicies ?? throw new ArgumentNullException(nameof(requirementPolicies));
        _applicabilityPolicies = applicabilityPolicies ?? throw new ArgumentNullException(nameof(applicabilityPolicies));
        _paramDefinitions = paramDefinitions ?? throw new ArgumentNullException(nameof(paramDefinitions));
        _capabilityProviders = capabilityProviders ?? throw new ArgumentNullException(nameof(capabilityProviders));
    }

    /// <inheritdoc />
    public async Task<Result<EvaluationInputContractV1>> GetAsync(
        EvaluationInputContractRequestV1 request,
        CancellationToken cancellationToken = default)
    {
        if (request is null)
            return Result<EvaluationInputContractV1>.Fail(
                HostErrorCodes.InvalidRequest,
                "Evaluation input contract request is required.");

        if (!string.Equals(
                request.ContractVersion?.Trim(),
                HostEvaluationInputContract.CurrentVersion,
                StringComparison.Ordinal))
        {
            return Result<EvaluationInputContractV1>.Fail(
                HostErrorCodes.InvalidRequest,
                $"Unsupported evaluation input contract contractVersion '{request.ContractVersion}'.");
        }

        try
        {
            var testItemId = TestItemId.Create(request.TestItemId);
            var testItem = await _testItems.GetByIdAsync(testItemId, cancellationToken);
            if (testItem is null)
                return Result<EvaluationInputContractV1>.Fail(
                    HostErrorCodes.NotFound,
                    $"Test item '{testItemId.Value}' was not found.");

            var selectedStandards = new List<Standard>();
            var selectedStandardIds = new HashSet<StandardId>();
            foreach (var rawStandardId in request.StandardIds ?? Array.Empty<string>())
            {
                var standardId = StandardId.Create(rawStandardId);
                if (!selectedStandardIds.Add(standardId))
                    continue;

                var standard = await _standards.GetByIdAsync(standardId, cancellationToken);
                if (standard is null)
                    return Result<EvaluationInputContractV1>.Fail(
                        HostErrorCodes.NotFound,
                        $"Standard '{standardId.Value}' was not found.");
                selectedStandards.Add(standard);
            }

            var selectedFamilies = new Dictionary<StandardFamilyId, StandardFamily>();
            foreach (var standard in selectedStandards.Where(item => item.FamilyId is not null))
            {
                var familyId = standard.FamilyId!;
                if (selectedFamilies.ContainsKey(familyId))
                    continue;
                var family = await _standardFamilies.GetByIdAsync(familyId, cancellationToken);
                if (family is null)
                    return Result<EvaluationInputContractV1>.Fail(
                        HostErrorCodes.NotFound,
                        $"Standard family '{familyId.Value}' was not found.");
                selectedFamilies[familyId] = family;
            }

            Buyer? buyer = null;
            if (!string.IsNullOrWhiteSpace(request.BuyerId))
            {
                var buyerId = BuyerId.Create(request.BuyerId);
                buyer = await _buyers.GetByIdAsync(buyerId, cancellationToken);
                if (buyer is null)
                    return Result<EvaluationInputContractV1>.Fail(
                        HostErrorCodes.NotFound,
                        $"Buyer '{buyerId.Value}' was not found.");
            }

            var state = new BuildState();
            await CollectRequirementAndApplicabilityPoliciesAsync(
                testItemId,
                buyer,
                selectedStandards,
                selectedFamilies.Values,
                state,
                cancellationToken);

            foreach (var standard in selectedStandards)
            {
                AddScopeContributions(standard.ProvidedParameters, $"Standard:{standard.Id.Value}", state);
                await LoadPublicationByReferenceAsync(
                    standard.RuleSetRef,
                    false,
                    state,
                    cancellationToken);
            }

            foreach (var family in selectedFamilies.Values)
            {
                AddScopeContributions(family.ProvidedParameters, $"StandardFamily:{family.Id.Value}", state);
                await LoadPublicationByReferenceAsync(
                    family.RuleSetRef,
                    false,
                    state,
                    cancellationToken);
            }

            var applicableBindings = await LoadApplicableBindingsAsync(
                testItemId,
                selectedStandardIds,
                selectedFamilies.Keys.ToHashSet(),
                state,
                cancellationToken);

            await CollectPackageSelectionsAsync(buyer, request, state, cancellationToken);
            await CollectBuyerManualPoliciesAsync(buyer, state, cancellationToken);
            CollectTestItemRequirements(testItem, state);
            await CollectCapabilityProvidersAsync(
                testItem,
                request,
                applicableBindings,
                state,
                cancellationToken);

            var fields = await BuildFieldsAsync(state, cancellationToken);
            var diagnostics = state.Diagnostics
                .OrderBy(item => item.Code, StringComparer.Ordinal)
                .ThenBy(item => item.Target ?? string.Empty, StringComparer.OrdinalIgnoreCase)
                .ThenBy(item => item.Message, StringComparer.Ordinal)
                .ToArray();

            return Result<EvaluationInputContractV1>.Ok(new EvaluationInputContractV1
            {
                ContractVersion = HostEvaluationInputContract.CurrentVersion,
                TestItemId = testItemId.Value,
                BuyerId = buyer?.Id.Value,
                StandardIds = selectedStandards.Select(item => item.Id.Value).ToArray(),
                RuleSetReferences = state.RuleSetReferences
                    .OrderBy(reference => reference, StringComparer.OrdinalIgnoreCase)
                    .ToArray(),
                Fields = fields,
                RequirementGroups = state.RequirementGroups.ToArray(),
                Diagnostics = diagnostics
            });
        }
        catch (DomainException ex)
        {
            return Result<EvaluationInputContractV1>.Fail(
                HostErrorCodes.InvalidRequest,
                ex.Message,
                ex.Code is null ? null : new[] { ex.Code });
        }
    }

    private async Task CollectRequirementAndApplicabilityPoliciesAsync(
        TestItemId testItemId,
        Buyer? buyer,
        IReadOnlyList<Standard> selectedStandards,
        IEnumerable<StandardFamily> selectedFamilies,
        BuildState state,
        CancellationToken cancellationToken)
    {
        var scopes = new List<(RuleSetScopeType ScopeType, string ScopeKey)>
        {
            (RuleSetScopeType.Global, string.Empty),
            (RuleSetScopeType.TestItem, testItemId.Value)
        };
        if (buyer is not null)
            scopes.Add((RuleSetScopeType.Buyer, buyer.Id.Value));

        foreach (var scope in scopes)
        {
            var requirementPolicies = await _requirementPolicies.ListByScopeAsync(
                scope.ScopeType,
                scope.ScopeKey,
                cancellationToken);
            foreach (var policy in requirementPolicies.Where(item =>
                         item.Status == ScopeStatus.Active && item.IsEnabled))
            {
                var publication = await _publications.GetByIdAsync(
                    policy.RuleSetPublicationId,
                    cancellationToken);
                if (publication is null)
                {
                    state.AddDiagnostic(
                        HostInputContractDiagnosticCodes.RuleSetNotFound,
                        $"Requirement policy '{policy.PolicyKey}' references missing publication '{policy.RuleSetPublicationId}'.",
                        policy.RuleSetPublicationId.ToString());
                    continue;
                }

                AnalyzePublication(
                    publication,
                    true,
                    $"RequirementPolicy:{policy.ScopeType}:{policy.ScopeKey}:{policy.PolicyKey}",
                    state);
            }

            var applicabilityPolicies = await _applicabilityPolicies.ListByScopeAsync(
                scope.ScopeType,
                scope.ScopeKey,
                cancellationToken);
            foreach (var policy in applicabilityPolicies.Where(item => item.Status == ScopeStatus.Active))
            {
                var paths = DeserializeConditionPaths(
                    policy.ConditionJson,
                    HostInputContractDiagnosticCodes.ApplicabilityConditionInvalid,
                    $"ApplicabilityPolicy:{policy.PolicyKey}",
                    state);
                foreach (var path in paths)
                    AddConditionUsage(path, $"ApplicabilityPolicy:{policy.PolicyKey}", state);
            }
        }

        foreach (var standard in selectedStandards)
        {
            var policies = await _applicabilityPolicies.ListByScopeAsync(
                RuleSetScopeType.Standard,
                standard.Id.Value,
                cancellationToken);
            foreach (var policy in policies.Where(item => item.Status == ScopeStatus.Active))
            {
                var paths = DeserializeConditionPaths(
                    policy.ConditionJson,
                    HostInputContractDiagnosticCodes.ApplicabilityConditionInvalid,
                    $"ApplicabilityPolicy:{policy.PolicyKey}",
                    state);
                foreach (var path in paths)
                    AddConditionUsage(path, $"ApplicabilityPolicy:{policy.PolicyKey}", state);
            }
        }

        foreach (var family in selectedFamilies)
        {
            var policies = await _applicabilityPolicies.ListByScopeAsync(
                RuleSetScopeType.StandardFamily,
                family.Id.Value,
                cancellationToken);
            foreach (var policy in policies.Where(item => item.Status == ScopeStatus.Active))
            {
                var paths = DeserializeConditionPaths(
                    policy.ConditionJson,
                    HostInputContractDiagnosticCodes.ApplicabilityConditionInvalid,
                    $"ApplicabilityPolicy:{policy.PolicyKey}",
                    state);
                foreach (var path in paths)
                    AddConditionUsage(path, $"ApplicabilityPolicy:{policy.PolicyKey}", state);
            }
        }
    }

    private async Task<IReadOnlyList<TestItemStandardBinding>> LoadApplicableBindingsAsync(
        TestItemId testItemId,
        HashSet<StandardId> selectedStandardIds,
        HashSet<StandardFamilyId> selectedFamilyIds,
        BuildState state,
        CancellationToken cancellationToken)
    {
        var all = await _bindings.ListByTestItemAsync(testItemId, cancellationToken);
        var applicable = all
            .Where(binding => binding.Status == ScopeStatus.Active)
            .Where(binding =>
                (binding.StandardId is not null && selectedStandardIds.Contains(binding.StandardId)) ||
                (binding.StandardFamilyId is not null && selectedFamilyIds.Contains(binding.StandardFamilyId)))
            .ToList();

        foreach (var binding in applicable)
        {
            var targetKey = binding.StandardId?.Value ?? binding.StandardFamilyId!.Value;
            var owner = $"Binding:{targetKey}";
            await LoadPublicationByReferenceAsync(
                binding.SupplementRuleSetRef,
                false,
                state,
                cancellationToken);

            foreach (var requirement in binding.ExtraParameterRequirements)
            {
                AddRequirement(
                    requirement,
                    $"{owner}/{requirement.ParamName}",
                    groupKey: null,
                    conditionalGroup: false,
                    state);
            }

            foreach (var capabilityBinding in binding.CapabilityBindings)
            {
                state.AddExplicitProviderReference(
                    capabilityBinding.Capability,
                    capabilityBinding.ProviderReference);
            }

            var bindingScopeKey = $"{testItemId.Value}:{targetKey}";
            var bindingPolicies = await _applicabilityPolicies.ListByScopeAsync(
                RuleSetScopeType.TestItemStandardBinding,
                bindingScopeKey,
                cancellationToken);
            foreach (var policy in bindingPolicies.Where(item => item.Status == ScopeStatus.Active))
            {
                var paths = DeserializeConditionPaths(
                    policy.ConditionJson,
                    HostInputContractDiagnosticCodes.ApplicabilityConditionInvalid,
                    $"ApplicabilityPolicy:{policy.PolicyKey}",
                    state);
                foreach (var path in paths)
                    AddConditionUsage(path, $"ApplicabilityPolicy:{policy.PolicyKey}", state);
            }
        }

        return applicable;
    }

    private async Task CollectPackageSelectionsAsync(
        Buyer? buyer,
        EvaluationInputContractRequestV1 request,
        BuildState state,
        CancellationToken cancellationToken)
    {
        if (buyer is null || request.PackageSelections is null || request.PackageSelections.Count == 0)
            return;

        foreach (var selection in request.PackageSelections)
        {
            if (selection is null || string.IsNullOrWhiteSpace(selection.PackageId))
                continue;

            var packageId = BuyerPackageId.Create(selection.PackageId);
            var package = buyer.FindPackage(packageId);
            if (package is null)
                continue;

            IEnumerable<PackageItemLine> lines;
            if (!string.IsNullOrWhiteSpace(selection.LineId))
            {
                var line = package.Lines.FirstOrDefault(item =>
                    string.Equals(item.LineId.Value, selection.LineId, StringComparison.OrdinalIgnoreCase));
                lines = line is null ? Array.Empty<PackageItemLine>() : new[] { line };
            }
            else
            {
                lines = package.Lines;
            }

            foreach (var line in lines)
            {
                var owner = $"BuyerPackageItem:{packageId.Value}:{line.LineId.Value}";
                await LoadPublicationByReferenceAsync(
                    line.RuleSetRef,
                    false,
                    state,
                    cancellationToken);

                foreach (var capabilityBinding in line.CapabilityBindings)
                {
                    state.AddExplicitProviderReference(
                        capabilityBinding.Capability,
                        capabilityBinding.ProviderReference);
                }

                var packageScopeKey = $"{packageId.Value}:{line.LineId.Value}";
                var packagePolicies = await _applicabilityPolicies.ListByScopeAsync(
                    RuleSetScopeType.BuyerPackageItem,
                    packageScopeKey,
                    cancellationToken);
                foreach (var policy in packagePolicies.Where(item => item.Status == ScopeStatus.Active))
                {
                    var paths = DeserializeConditionPaths(
                        policy.ConditionJson,
                        HostInputContractDiagnosticCodes.ApplicabilityConditionInvalid,
                        $"ApplicabilityPolicy:{policy.PolicyKey}",
                        state);
                    foreach (var path in paths)
                        AddConditionUsage(path, $"ApplicabilityPolicy:{policy.PolicyKey}", state);
                }
            }
        }
    }

    private async Task CollectBuyerManualPoliciesAsync(
        Buyer? buyer,
        BuildState state,
        CancellationToken cancellationToken)
    {
        if (buyer is null)
            return;

        foreach (var policy in buyer.ManualPolicies.Where(item => item.IsEnabled))
        {
            switch (policy.PolicyType)
            {
                case BuyerManualPolicyType.RequirementPolicy:
                    await LoadPublicationByReferenceAsync(
                        policy.RuleSetRef,
                        true,
                        state,
                        cancellationToken);
                    foreach (var target in policy.TargetParameters)
                        AddProduced(target, $"BuyerManualPolicy:{policy.PolicyKey}", true, state);
                    break;

                case BuyerManualPolicyType.OverrideRuleSet:
                    await LoadPublicationByReferenceAsync(
                        policy.RuleSetRef,
                        false,
                        state,
                        cancellationToken);
                    foreach (var target in policy.TargetParameters)
                        AddProduced(target, $"BuyerManualPolicy:{policy.PolicyKey}", false, state);
                    break;
            }
        }
    }

    private void CollectTestItemRequirements(TestItem testItem, BuildState state)
    {
        foreach (var group in testItem.RequirementGroups)
        {
            var activationJson = group.ActivationConditionJson;
            var conditionInputs = string.IsNullOrWhiteSpace(activationJson)
                ? Array.Empty<string>()
                : DeserializeConditionPaths(
                    activationJson,
                    HostInputContractDiagnosticCodes.GroupConditionInvalid,
                    $"RequirementGroup:{group.GroupKey}",
                    state);

            foreach (var path in conditionInputs)
                AddConditionUsage(path, $"RequirementGroup:{group.GroupKey}", state);

            var requirementParams = new List<string>();
            foreach (var requirement in group.Requirements)
            {
                requirementParams.Add(requirement.ParamName);
                AddRequirement(
                    requirement,
                    $"Requirement:{group.GroupKey}/{requirement.ParamName}",
                    group.GroupKey,
                    conditionalGroup: !string.IsNullOrWhiteSpace(activationJson),
                    state);
            }

            state.RequirementGroups.Add(new EvaluationInputRequirementGroupV1(
                group.GroupKey,
                group.DisplayName,
                group.Role,
                activationJson,
                conditionInputs,
                requirementParams));
        }
    }

    private async Task CollectCapabilityProvidersAsync(
        TestItem testItem,
        EvaluationInputContractRequestV1 request,
        IReadOnlyList<TestItemStandardBinding> bindings,
        BuildState state,
        CancellationToken cancellationToken)
    {
        foreach (var selection in request.CapabilitySelections ?? Array.Empty<EvaluationExchangeCapabilitySelectionInputV1>())
        {
            if (selection is not null && !string.IsNullOrWhiteSpace(selection.Capability))
            {
                state.AddExplicitProviderReference(
                    selection.Capability,
                    selection.ProviderReference);
            }
        }

        var requiredCapabilities = testItem.RequirementGroups
            .SelectMany(group => group.RequiredCapabilities)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        foreach (var capability in state.ExplicitProviderReferences.Keys
                     .Union(requiredCapabilities, StringComparer.OrdinalIgnoreCase))
        {
            var descriptors = await _capabilityProviders.ListByCapabilityAsync(capability, cancellationToken);
            var explicitReferences = state.ExplicitProviderReferences.TryGetValue(capability, out var refs)
                ? refs
                : new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            if (explicitReferences.Count > 0)
            {
                foreach (var reference in explicitReferences)
                {
                    var descriptor = descriptors.FirstOrDefault(item =>
                        string.Equals(item.ProviderReference, reference, StringComparison.OrdinalIgnoreCase));
                    if (descriptor is null)
                    {
                        state.AddDiagnostic(
                            HostInputContractDiagnosticCodes.CapabilityProviderNotFound,
                            $"Capability provider '{reference}' was not found for capability '{capability}'.",
                            reference);
                        continue;
                    }

                    await AddProviderAsync(descriptor, state, cancellationToken);
                }

                continue;
            }

            foreach (var descriptor in descriptors.Where(item =>
                         item.Status == ScopeStatus.Active &&
                         !string.IsNullOrWhiteSpace(item.RuleSetReference)))
            {
                await AddProviderAsync(descriptor, state, cancellationToken);
            }
        }
    }

    private async Task AddProviderAsync(
        CapabilityProviderDescriptor descriptor,
        BuildState state,
        CancellationToken cancellationToken)
    {
        if (descriptor.Status != ScopeStatus.Active || string.IsNullOrWhiteSpace(descriptor.RuleSetReference))
            return;

        await LoadPublicationByReferenceAsync(
            descriptor.RuleSetReference,
            false,
            state,
            cancellationToken);

        var scopeReference = $"{descriptor.Kind}:{descriptor.ScopeKey}";
        foreach (var contribution in descriptor.ProvidedParameters)
        {
            AddProduced(contribution.ParamName, $"Contribution:{scopeReference}", false, state);
            foreach (var requiredInput in contribution.RequiredInputs)
                AddRequiredInput(requiredInput, $"Contribution:{scopeReference}:RequiredInput", state);
        }
    }

    private static void AddScopeContributions(
        IEnumerable<StandardParameterContribution> contributions,
        string scopeReference,
        BuildState state)
    {
        foreach (var contribution in contributions)
        {
            AddProduced(contribution.ParamName, $"Contribution:{scopeReference}", false, state);
            foreach (var requiredInput in contribution.RequiredInputs)
                AddRequiredInput(requiredInput, $"Contribution:{scopeReference}:RequiredInput", state);
        }
    }

    private static void AddRequirement(
        TestItemParameterRequirement requirement,
        string owner,
        string? groupKey,
        bool conditionalGroup,
        BuildState state)
    {
        var builder = state.GetField(requirement.ParamName);
        builder.UsedBy.Add(owner);
        if (!string.IsNullOrWhiteSpace(groupKey))
            builder.RequirementGroups.Add(groupKey);
        builder.MissingPolicy ??= requirement.MissingPolicy;
        if (builder.DefaultValue is null && requirement.DefaultValue is not null)
            builder.DefaultValue = requirement.DefaultValue;

        if (requirement.IsRequired &&
            requirement.MissingPolicy is RequirementMissingPolicy.RequireInput
                or RequirementMissingPolicy.FailValidation)
        {
            builder.Required = true;
        }

        if (conditionalGroup)
            builder.ConditionallyRequired = true;
    }

    private static void AddConditionUsage(string path, string owner, BuildState state)
    {
        var builder = state.GetField(path);
        builder.UsedBy.Add(owner);
        builder.ConditionallyRequired = true;
    }

    private static void AddRequiredInput(string path, string owner, BuildState state)
    {
        var builder = state.GetField(path);
        builder.UsedBy.Add(owner);
        builder.Required = true;
    }

    private static void AddProduced(string path, string producer, bool isPolicyDerived, BuildState state)
    {
        var builder = state.GetField(path);
        builder.ProducedBy.Add(producer);
        if (isPolicyDerived)
            builder.PolicyDerived = true;
        else
            builder.LayerDerived = true;
    }

    private async Task LoadPublicationByReferenceAsync(
        string? reference,
        bool isControlPolicy,
        BuildState state,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(reference))
            return;

        var normalized = reference.Trim();
        var publication = await _publications.GetByReferenceAsync(normalized, cancellationToken);
        if (publication is null)
        {
            state.AddDiagnostic(
                HostInputContractDiagnosticCodes.RuleSetNotFound,
                $"Referenced rule set '{normalized}' was not found.",
                normalized);
            return;
        }

        AnalyzePublication(publication, isControlPolicy, normalized, state);
    }

    private static void AnalyzePublication(
        RuleSetPublication publication,
        bool isControlPolicy,
        string owner,
        BuildState state)
    {
        if (!state.AnalyzedRuleSetReferences.Add(publication.Reference))
            return;

        state.RuleSetReferences.Add(publication.Reference);

        OdmNx.ParamEngine.Core.Evaluation.RuleSetSnapshot snapshot;
        try
        {
            snapshot = CoreRuleSetJson.DeserializeRuleSet(publication.RuleSetJson);
        }
        catch (Exception ex) when (ex is InvalidOperationException or JsonException)
        {
            state.AddDiagnostic(
                HostInputContractDiagnosticCodes.RuleSetInvalid,
                $"Rule set '{publication.Reference}' could not be parsed: {ex.Message}",
                publication.Reference);
            return;
        }

        var usage = ConditionFieldPathExtractor.Extract(snapshot);
        foreach (var path in usage.ConditionPaths.Concat(usage.ActionValuePaths))
            AddConditionUsage(path, $"RuleSet:{publication.Reference}", state);

        foreach (var target in usage.AssignedTargets)
        {
            if (target.StartsWith(HostCapabilityControlOutputs.ProviderPrefix, StringComparison.OrdinalIgnoreCase))
                continue;

            AddProduced(
                target,
                $"RuleSet:{publication.Reference}",
                isControlPolicy,
                state);
        }
    }

    private IReadOnlyList<string> DeserializeConditionPaths(
        string conditionJson,
        string errorCode,
        string owner,
        BuildState state)
    {
        try
        {
            var node = JsonSerializer.Deserialize<ConditionNode>(conditionJson, CoreRuleSetJson.Options);
            return node is null
                ? Array.Empty<string>()
                : ConditionFieldPathExtractor.ExtractConditionPaths(node);
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException)
        {
            state.AddDiagnostic(errorCode, $"Condition JSON for '{owner}' is invalid: {ex.Message}", owner);
            return Array.Empty<string>();
        }
    }

    private async Task<IReadOnlyList<EvaluationInputFieldV1>> BuildFieldsAsync(
        BuildState state,
        CancellationToken cancellationToken)
    {
        var result = new List<EvaluationInputFieldV1>();
        var definitionCache = new Dictionary<string, ParamDefinition?>(StringComparer.OrdinalIgnoreCase);

        async Task<ParamDefinition?> GetDefinitionAsync(string path)
        {
            if (definitionCache.TryGetValue(path, out var cached))
                return cached;

            var definition = await _paramDefinitions.GetByNameAsync(path, cancellationToken);
            definitionCache[path] = definition;
            return definition;
        }

        foreach (var builder in state.Fields.Values.OrderBy(item => item.Path, StringComparer.OrdinalIgnoreCase))
        {
            var source = ClassifySource(builder);
            var definition = await GetDefinitionAsync(builder.Path);
            if (definition is null && builder.Path.Contains('.'))
            {
                var rootPath = builder.Path[..builder.Path.IndexOf('.')];
                var rootDefinition = await GetDefinitionAsync(rootPath);
                if (rootDefinition is null && source == EvaluationInputFieldSource.ExternalInput)
                {
                    state.AddDiagnostic(
                        HostInputContractDiagnosticCodes.FieldUndeclared,
                        $"External input field '{builder.Path}' is referenced but has no ParamDefinition.",
                        builder.Path);
                }
            }
            else if (definition is null && source == EvaluationInputFieldSource.ExternalInput)
            {
                state.AddDiagnostic(
                    HostInputContractDiagnosticCodes.FieldUndeclared,
                    $"External input field '{builder.Path}' is referenced but has no ParamDefinition.",
                    builder.Path);
            }

            result.Add(new EvaluationInputFieldV1
            {
                Path = builder.Path,
                Source = source,
                ValueType = definition?.ValueType,
                DisplayName = definition?.DisplayName,
                Description = definition?.Description,
                Unit = definition?.Unit,
                AllowedValues = definition is { AllowedValues.Count: > 0 }
                    ? definition.AllowedValues.ToArray()
                    : null,
                Precision = definition?.Precision,
                Required = source == EvaluationInputFieldSource.ExternalInput && builder.Required,
                ConditionallyRequired = source == EvaluationInputFieldSource.ExternalInput && builder.ConditionallyRequired,
                MissingPolicy = builder.MissingPolicy,
                DefaultValue = builder.DefaultValue,
                RequirementGroups = builder.RequirementGroups
                    .OrderBy(item => item, StringComparer.OrdinalIgnoreCase)
                    .ToArray(),
                UsedBy = builder.UsedBy
                    .OrderBy(item => item, StringComparer.OrdinalIgnoreCase)
                    .ToArray(),
                ProducedBy = builder.ProducedBy
                    .OrderBy(item => item, StringComparer.OrdinalIgnoreCase)
                    .ToArray()
            });
        }

        return result;
    }

    private static EvaluationInputFieldSource ClassifySource(FieldBuilder builder)
    {
        if (IsHostInjected(builder.Path))
            return EvaluationInputFieldSource.HostInjected;
        if (builder.PolicyDerived)
            return EvaluationInputFieldSource.PolicyDerived;
        if (builder.LayerDerived)
            return EvaluationInputFieldSource.LayerOutput;
        return EvaluationInputFieldSource.ExternalInput;
    }

    private static bool IsHostInjected(string path)
        => string.Equals(path, "MenuName", StringComparison.OrdinalIgnoreCase) ||
           path.StartsWith("Manual.", StringComparison.OrdinalIgnoreCase);

    private sealed class BuildState
    {
        public Dictionary<string, FieldBuilder> Fields { get; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, HashSet<string>> ExplicitProviderReferences { get; } =
            new(StringComparer.OrdinalIgnoreCase);
        public HashSet<string> RuleSetReferences { get; } = new(StringComparer.OrdinalIgnoreCase);
        public HashSet<string> AnalyzedRuleSetReferences { get; } = new(StringComparer.OrdinalIgnoreCase);
        public List<EvaluationInputRequirementGroupV1> RequirementGroups { get; } = new();
        public List<EvaluationExchangeDiagnosticV1> Diagnostics { get; } = new();
        private readonly HashSet<string> _diagnosticKeys = new(StringComparer.OrdinalIgnoreCase);

        public FieldBuilder GetField(string path)
        {
            var normalized = path?.Trim() ?? string.Empty;
            if (!Fields.TryGetValue(normalized, out var builder))
            {
                builder = new FieldBuilder(normalized);
                Fields[normalized] = builder;
            }

            return builder;
        }

        public void AddExplicitProviderReference(string capability, string providerReference)
        {
            if (string.IsNullOrWhiteSpace(capability) || string.IsNullOrWhiteSpace(providerReference))
                return;

            var key = capability.Trim();
            if (!ExplicitProviderReferences.TryGetValue(key, out var references))
            {
                references = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                ExplicitProviderReferences[key] = references;
            }

            references.Add(providerReference.Trim());
        }

        public void AddDiagnostic(string code, string message, string? target)
        {
            var key = $"{code}|{target}|{message}";
            if (_diagnosticKeys.Add(key))
                Diagnostics.Add(new EvaluationExchangeDiagnosticV1(code, message, target));
        }
    }

    private sealed class FieldBuilder
    {
        public FieldBuilder(string path) => Path = path;

        public string Path { get; }
        public HashSet<string> UsedBy { get; } = new(StringComparer.OrdinalIgnoreCase);
        public HashSet<string> ProducedBy { get; } = new(StringComparer.OrdinalIgnoreCase);
        public HashSet<string> RequirementGroups { get; } = new(StringComparer.OrdinalIgnoreCase);
        public bool Required { get; set; }
        public bool ConditionallyRequired { get; set; }
        public bool PolicyDerived { get; set; }
        public bool LayerDerived { get; set; }
        public RequirementMissingPolicy? MissingPolicy { get; set; }
        public object? DefaultValue { get; set; }
    }
}
