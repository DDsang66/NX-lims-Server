using System.Text.Json;
using OdmNx.Host.Application.Contracts;
using OdmNx.Host.Application.Interfaces;
using OdmNx.Host.Application.Services;
using OdmNx.Host.Domain.Aggregates.Bindings;
using OdmNx.Host.Domain.Aggregates.Buyers;
using OdmNx.Host.Domain.Aggregates.ParameterScopes;
using OdmNx.Host.Domain.Aggregates.Publications;
using OdmNx.Host.Domain.Enums;
using OdmNx.Host.Domain.Primitives;
using OdmNx.Host.Domain.ValueObjects;
using OdmNx.ParamEngine.Core.Evaluation;
using OdmNx.ParamEngine.Core.Expressions;

namespace OdmNx.Host.Application.Orchestration;

/// <summary>
/// 求值计划解析器：
/// 1) 解析 RequirementPolicy / BuyerManual RequirementPolicy 控制层；
/// 2) 结合控制输出与输入展开激活的需求组与匹配绑定需求；
/// 3) 汇总套餐行、绑定补充、标准/标准族规则层，按参数贡献依赖构建 DAG 并拓扑排序。
/// </summary>
public sealed class EvaluationPlanResolver : IEvaluationPlanResolver
{
    private readonly ITestItemRepository _testItems;
    private readonly IStandardRepository _standards;
    private readonly IStandardFamilyRepository _standardFamilies;
    private readonly IBuyerRepository _buyers;
    private readonly ITestItemStandardBindingRepository _bindings;
    private readonly IRequirementPolicyRepository _requirementPolicies;
    private readonly IRuleSetPublicationRepository _publications;
    private readonly ICapabilityProviderCatalog _capabilityProviders;
    private readonly IConditionEvaluator _conditionEvaluator;

    /// <summary>注入运行时解析所需的配置仓储、能力提供者目录与 Core 条件求值器。</summary>
    public EvaluationPlanResolver(
        ITestItemRepository testItems,
        IStandardRepository standards,
        IStandardFamilyRepository standardFamilies,
        IBuyerRepository buyers,
        ITestItemStandardBindingRepository bindings,
        IRequirementPolicyRepository requirementPolicies,
        IRuleSetPublicationRepository publications,
        ICapabilityProviderCatalog capabilityProviders,
        IConditionEvaluator conditionEvaluator)
    {
        _testItems = testItems ?? throw new ArgumentNullException(nameof(testItems));
        _standards = standards ?? throw new ArgumentNullException(nameof(standards));
        _standardFamilies = standardFamilies ?? throw new ArgumentNullException(nameof(standardFamilies));
        _buyers = buyers ?? throw new ArgumentNullException(nameof(buyers));
        _bindings = bindings ?? throw new ArgumentNullException(nameof(bindings));
        _requirementPolicies = requirementPolicies ?? throw new ArgumentNullException(nameof(requirementPolicies));
        _publications = publications ?? throw new ArgumentNullException(nameof(publications));
        _capabilityProviders = capabilityProviders ?? throw new ArgumentNullException(nameof(capabilityProviders));
        _conditionEvaluator = conditionEvaluator ?? throw new ArgumentNullException(nameof(conditionEvaluator));
    }

    /// <summary>解析控制输出层：Active RequirementPolicy 与 BuyerManual RequirementPolicy。</summary>
    public async Task<Result<ControlLayerResolution>> ResolveControlLayersAsync(
        EvaluationRequest request,
        PackageSelectionResolution packageSelections,
        ApplicabilityResolution applicability,
        CancellationToken cancellationToken = default)
    {
        if (request is null)
            return FailControl(HostErrorCodes.InvalidRequest, "Evaluation request is required.");
        if (packageSelections is null || applicability is null)
            return FailControl(HostErrorCodes.InvalidRequest, "Package/applicability resolution is required.");

        try
        {
            var testItemId = TestItemId.Create(request.TestItemId);
            var testItem = await _testItems.GetByIdAsync(testItemId, cancellationToken);
            if (testItem is null)
                return FailControl(HostErrorCodes.NotFound, $"Test item '{testItemId.Value}' was not found.");

            var layers = new Dictionary<string, EvaluationPlanLayer>(StringComparer.OrdinalIgnoreCase);

            var scopes = new List<(RuleSetScopeType ScopeType, string ScopeKey)>
            {
                (RuleSetScopeType.Global, string.Empty),
                (RuleSetScopeType.TestItem, testItemId.Value)
            };
            Buyer? buyer = null;
            if (!string.IsNullOrWhiteSpace(request.BuyerId))
            {
                var buyerId = BuyerId.Create(request.BuyerId);
                buyer = await _buyers.GetByIdAsync(buyerId, cancellationToken);
                if (buyer is null)
                    return FailControl(HostErrorCodes.NotFound, $"Buyer '{buyerId.Value}' was not found.");
                scopes.Add((RuleSetScopeType.Buyer, buyerId.Value));
            }

            foreach (var scope in scopes)
            {
                var policies = await _requirementPolicies.ListByScopeAsync(
                    scope.ScopeType,
                    scope.ScopeKey,
                    cancellationToken);
                foreach (var policy in policies.Where(policy => policy.Status == ScopeStatus.Active))
                {
                    var publication = await _publications.GetByIdAsync(policy.RuleSetPublicationId, cancellationToken);
                    if (publication is null)
                    {
                        return FailControl(
                            HostErrorCodes.DomainRuleViolation,
                            $"Requirement policy '{policy.PolicyKey}' references missing rule set publication '{policy.RuleSetPublicationId}'.");
                    }

                    if (publication.Status is not (RuleSetPublicationStatus.Published or RuleSetPublicationStatus.Active))
                    {
                        return FailControl(
                            HostErrorCodes.DomainRuleViolation,
                            $"Requirement policy '{policy.PolicyKey}' references publication '{publication.Reference}' with status {publication.Status}.");
                    }

                    var layerKey = $"RequirementPolicy:{policy.ScopeType}:{policy.ScopeKey}:{policy.PolicyKey}";
                    if (!layers.ContainsKey(layerKey))
                    {
                        layers[layerKey] = new EvaluationPlanLayer(
                            layerKey,
                            policy.ScopeType,
                            policy.ScopeKey,
                            publication.Reference,
                            0,
                            true,
                            Array.Empty<string>(),
                            Array.Empty<string>(),
                            Array.Empty<string>());
                    }
                }
            }

            if (buyer is not null)
            {
                foreach (var policy in buyer.ManualPolicies
                             .Where(policy =>
                                 policy.IsEnabled &&
                                 policy.PolicyType == BuyerManualPolicyType.RequirementPolicy &&
                                 !string.IsNullOrWhiteSpace(policy.RuleSetRef)))
                {
                    var layerKey = $"BuyerManual:{buyer.Id.Value}:{policy.PolicyKey}";
                    if (!layers.ContainsKey(layerKey))
                    {
                        layers[layerKey] = new EvaluationPlanLayer(
                            layerKey,
                            RuleSetScopeType.Buyer,
                            buyer.Id.Value,
                            policy.RuleSetRef.Trim(),
                            0,
                            true,
                            Array.Empty<string>(),
                            ProvidedParameterList(policy.TargetParameters),
                            Array.Empty<string>());
                    }
                }
            }

            var ordered = layers.Values
                .OrderBy(layer => layer.ScopeType)
                .ThenBy(layer => layer.ScopeKey, StringComparer.OrdinalIgnoreCase)
                .ThenBy(layer => layer.LayerKey, StringComparer.OrdinalIgnoreCase)
                .ToArray();

            return Result<ControlLayerResolution>.Ok(
                new ControlLayerResolution(ordered, Array.Empty<EvaluationDiagnostic>()));
        }
        catch (DomainException ex)
        {
            return Result<ControlLayerResolution>.Fail(
                HostErrorCodes.InvalidRequest,
                ex.Message,
                ex.Code is null ? null : new[] { ex.Code });
        }
    }

    /// <summary>基于控制输出展开需求并生成已拓扑排序的完整求值计划。</summary>
    public async Task<Result<EvaluationPlanSnapshot>> ResolveAsync(
        EvaluationRequest request,
        PackageSelectionResolution packageSelections,
        ApplicabilityResolution applicability,
        IReadOnlyDictionary<string, object?> controlOutputs,
        IReadOnlyList<EvaluationPlanLayer> controlLayers,
        CancellationToken cancellationToken = default)
    {
        if (request is null)
            return FailPlan(HostErrorCodes.InvalidRequest, "Evaluation request is required.");
        if (packageSelections is null || applicability is null || controlOutputs is null || controlLayers is null)
            return FailPlan(HostErrorCodes.InvalidRequest, "Runtime resolution inputs must not be null.");

        try
        {
            var testItemId = TestItemId.Create(request.TestItemId);
            var testItem = await _testItems.GetByIdAsync(testItemId, cancellationToken);
            if (testItem is null)
                return FailPlan(HostErrorCodes.NotFound, $"Test item '{testItemId.Value}' was not found.");

            var standardIds = ParseStandardIds(request.StandardIds);
            var selectedStandards = new List<Standard>();
            foreach (var standardId in standardIds)
            {
                var standard = await _standards.GetByIdAsync(standardId, cancellationToken);
                if (standard is null)
                    return FailPlan(HostErrorCodes.NotFound, $"Standard '{standardId.Value}' was not found.");
                selectedStandards.Add(standard);
            }

            var standardFamilyMap = selectedStandards
                .Where(standard => standard.FamilyId is not null)
                .ToDictionary(standard => standard.Id, standard => standard.FamilyId!);
            var families = new Dictionary<StandardFamilyId, StandardFamily>();
            foreach (var familyId in standardFamilyMap.Values.Distinct())
            {
                var family = await _standardFamilies.GetByIdAsync(familyId, cancellationToken);
                if (family is null)
                    return FailPlan(HostErrorCodes.NotFound, $"Standard family '{familyId.Value}' was not found.");
                families[familyId] = family;
            }

            Buyer? buyer = null;
            if (!string.IsNullOrWhiteSpace(request.BuyerId))
            {
                var buyerId = BuyerId.Create(request.BuyerId);
                buyer = await _buyers.GetByIdAsync(buyerId, cancellationToken);
                if (buyer is null)
                    return FailPlan(HostErrorCodes.NotFound, $"Buyer '{buyerId.Value}' was not found.");
            }

            if (IsTargetNotApplicable(applicability.Decisions, ApplicabilityTargetType.TestItem, testItemId.Value))
            {
                return Result<EvaluationPlanSnapshot>.Ok(
                    new EvaluationPlanSnapshot(
                        Array.Empty<EvaluationPlanLayer>(),
                        Array.Empty<EffectiveRequirement>(),
                        Array.Empty<EvaluationDiagnostic>()));
            }

            var applicableStandards = selectedStandards
                .Where(standard => !IsTargetNotApplicable(
                    applicability.Decisions,
                    ApplicabilityTargetType.Standard,
                    standard.Id.Value))
                .ToList();
            var applicableStandardIds = applicableStandards.Select(standard => standard.Id).ToHashSet();
            var applicableFamilyIds = applicableStandards
                .Where(standard => standard.FamilyId is not null)
                .Select(standard => standard.FamilyId!)
                .ToHashSet();

            var bindings = (await _bindings.ListByTestItemAsync(testItemId, cancellationToken))
                .Where(binding => binding.Status == ScopeStatus.Active)
                .Where(binding =>
                    (binding.StandardId is not null && applicableStandardIds.Contains(binding.StandardId)) ||
                    (binding.StandardFamilyId is not null && applicableFamilyIds.Contains(binding.StandardFamilyId)))
                .ToList();

            var diagnostics = new List<EvaluationDiagnostic>();
            var requirements = new List<EffectiveRequirement>();
            var requiredCapabilities = new List<string>();
            var conditionValues = RuntimeConditionContextBuilder.Build(request, packageSelections, controlOutputs);
            var conditionContext = new ConditionContext(conditionValues);

            ExpandRequirements(
                testItem,
                applicability,
                conditionContext,
                requirements,
                requiredCapabilities,
                diagnostics);
            ExpandBindingRequirements(bindings, applicability, requirements);

            var layerBuilders = new List<LayerBuilder>();
            var seenLayerKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            // 控制层（已由编排器执行，但仍完整保留在计划快照中供重放/审计）。
            foreach (var controlLayer in controlLayers)
            {
                if (seenLayerKeys.Add(controlLayer.LayerKey))
                {
                    layerBuilders.Add(new LayerBuilder(
                        controlLayer.LayerKey,
                        controlLayer.ScopeType,
                        controlLayer.ScopeKey,
                        controlLayer.RuleSetReference,
                        controlLayer.Stage,
                        true,
                        controlLayer.ProvidedParameters,
                        controlLayer.RequiredInputs,
                        controlLayer.PackageId,
                        controlLayer.PackageLineId,
                        controlLayer.ProvidedParameters.Select(param =>
                            new ProviderMetadata(param, false, null)).ToList(),
                        HostParameterSourcePriorities.ControlRule,
                        null,
                        ParameterSourceKind.ControlRule));
                }
            }

            // 买家 manual 覆盖层。
            if (buyer is not null)
            {
                foreach (var policy in buyer.ManualPolicies
                             .Where(policy =>
                                 policy.IsEnabled &&
                                 policy.PolicyType == BuyerManualPolicyType.OverrideRuleSet &&
                                 !string.IsNullOrWhiteSpace(policy.RuleSetRef)))
                {
                    var layerKey = $"BuyerManual:{buyer.Id.Value}:{policy.PolicyKey}";
                    if (!seenLayerKeys.Add(layerKey))
                        continue;

                    var provided = ProvidedParameterList(policy.TargetParameters);
                    layerBuilders.Add(new LayerBuilder(
                        layerKey,
                        RuleSetScopeType.Buyer,
                        buyer.Id.Value,
                        policy.RuleSetRef.Trim(),
                        30,
                        false,
                        provided,
                        Array.Empty<string>(),
                        null,
                        null,
                        provided.Select(param => new ProviderMetadata(param, false, null)).ToList(),
                        HostParameterSourcePriorities.BuyerManualOverride,
                        null,
                        ParameterSourceKind.BuyerManualOverride));
                }
            }

            // 套餐行规则集层。
            foreach (var selection in packageSelections.Decisions
                         .Where(decision => !string.IsNullOrWhiteSpace(decision.RuleSetRef)))
            {
                var scopeKey = $"{selection.PackageId}:{selection.PackageLineId ?? "*"}";
                var layerKey = $"BuyerPackageItem:{scopeKey}";
                if (!seenLayerKeys.Add(layerKey))
                    continue;

                layerBuilders.Add(new LayerBuilder(
                    layerKey,
                    RuleSetScopeType.BuyerPackageItem,
                    scopeKey,
                    selection.RuleSetRef!.Trim(),
                    10,
                    false,
                    Array.Empty<string>(),
                    Array.Empty<string>(),
                    selection.PackageId,
                    selection.PackageLineId,
                    new List<ProviderMetadata>(),
                    HostParameterSourcePriorities.BuyerPackageRule,
                    null,
                    ParameterSourceKind.BuyerPackageRule));
            }

            // 绑定补充规则集层。
            foreach (var binding in bindings.Where(binding => !string.IsNullOrWhiteSpace(binding.SupplementRuleSetRef)))
            {
                var targetKey = binding.StandardId?.Value ?? binding.StandardFamilyId!.Value;
                var scopeKey = $"{testItemId.Value}:{targetKey}";
                var layerKey = $"TestItemStandardBinding:{scopeKey}";
                if (!seenLayerKeys.Add(layerKey))
                    continue;

                layerBuilders.Add(new LayerBuilder(
                    layerKey,
                    RuleSetScopeType.TestItemStandardBinding,
                    scopeKey,
                    binding.SupplementRuleSetRef!.Trim(),
                    25,
                    false,
                    Array.Empty<string>(),
                    Array.Empty<string>(),
                    null,
                    null,
                    new List<ProviderMetadata>(),
                    HostParameterSourcePriorities.SupplementRule,
                    null,
                    ParameterSourceKind.SupplementRule));
            }

            // 标准层与标准族层。
            AddScopeLayer(
                applicableStandards,
                layerBuilders,
                seenLayerKeys,
                standard => standard.RuleSetRef,
                standard => standard.Id.Value,
                standard => standard.ProvidedParameters,
                RuleSetScopeType.Standard,
                standard => standard.SourcePriority);
            AddScopeLayer(
                families.Values.Where(family => applicableFamilyIds.Contains(family.Id)),
                layerBuilders,
                seenLayerKeys,
                family => family.RuleSetRef,
                family => family.Id.Value,
                family => family.ProvidedParameters,
                RuleSetScopeType.StandardFamily,
                family => family.SourcePriority);

            var capabilityResolution = await ResolveCapabilityProvidersAsync(
                request,
                buyer,
                packageSelections,
                bindings,
                controlOutputs,
                requiredCapabilities,
                layerBuilders,
                seenLayerKeys,
                cancellationToken);
            if (capabilityResolution.IsFailure)
                return Result<EvaluationPlanSnapshot>.Fail(capabilityResolution.Error!);

            var hiddenRequirementParameters = requirements
                .Where(requirement => !requirement.IsEligibleAsCondition)
                .Select(requirement => requirement.ParamName)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            var dependencyErrors = BuildDependencies(
                layerBuilders,
                request.Inputs,
                controlOutputs,
                hiddenRequirementParameters);
            if (dependencyErrors.Count > 0)
            {
                var hasMissing = dependencyErrors.Any(error => error.Code == HostErrorCodes.MissingProducer);
                var code = hasMissing ? HostErrorCodes.MissingProducer : HostErrorCodes.ConfigurationConflict;
                var message = hasMissing
                    ? "Evaluation plan is missing required input providers."
                    : "Evaluation plan has conflicting input providers.";
                return Result<EvaluationPlanSnapshot>.Fail(
                    code,
                    message,
                    dependencyErrors.Select(error => error.Message).ToArray());
            }

            var ordered = TopologicalSort(layerBuilders);
            if (ordered is null)
            {
                return FailPlan(
                    HostErrorCodes.ConfigurationConflict,
                    "Evaluation plan contains a cyclic layer dependency.");
            }

            var hiddenConditionParameters = requirements
                .Where(requirement => !requirement.IsEligibleAsCondition)
                .Select(requirement => requirement.ParamName)
                .Concat(ordered.SelectMany(layer => layer.HiddenConditionParameters))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();

            return Result<EvaluationPlanSnapshot>.Ok(
                new EvaluationPlanSnapshot(ordered, requirements, diagnostics)
                {
                    CapabilityProviderDecisions = capabilityResolution.Value!,
                    HiddenConditionParameters = hiddenConditionParameters
                });
        }
        catch (DomainException ex)
        {
            return Result<EvaluationPlanSnapshot>.Fail(
                HostErrorCodes.InvalidRequest,
                ex.Message,
                ex.Code is null ? null : new[] { ex.Code });
        }
    }

    private void ExpandRequirements(
        Domain.Aggregates.TestItems.TestItem testItem,
        ApplicabilityResolution applicability,
        ConditionContext conditionContext,
        List<EffectiveRequirement> requirements,
        List<string> requiredCapabilities,
        List<EvaluationDiagnostic> diagnostics)
    {
        foreach (var group in testItem.RequirementGroups)
        {
            var groupNotApplicable = IsTargetNotApplicable(
                applicability.Decisions,
                ApplicabilityTargetType.RequirementGroup,
                group.GroupKey);

            if (!groupNotApplicable && !IsRequirementGroupActive(group, conditionContext, diagnostics))
                continue;

            if (!groupNotApplicable)
            {
                foreach (var capability in group.RequiredCapabilities)
                {
                    if (!requiredCapabilities.Any(existing =>
                            string.Equals(existing, capability, StringComparison.OrdinalIgnoreCase)))
                    {
                        requiredCapabilities.Add(capability);
                    }
                }
            }

            foreach (var requirement in group.Requirements)
            {
                var isNotApplicable = groupNotApplicable || IsTargetNotApplicable(
                    applicability.Decisions,
                    ApplicabilityTargetType.Parameter,
                    requirement.ParamName);

                requirements.Add(new EffectiveRequirement(
                    group.GroupKey,
                    group.DisplayName,
                    group.Role,
                    requirement.ParamName,
                    requirement.IsRequired,
                    requirement.MissingPolicy,
                    requirement.DefaultValue,
                    requirement.SourcePreference,
                    isNotApplicable,
                    requirement.IsSealed,
                    requirement.SourcePrecedence,
                    requirement.IsEligibleAsCondition));
            }
        }
    }

    private bool IsRequirementGroupActive(
        Domain.Aggregates.TestItems.RequirementGroup group,
        ConditionContext conditionContext,
        List<EvaluationDiagnostic> diagnostics)
    {
        if (string.IsNullOrWhiteSpace(group.ActivationConditionJson))
            return true;

        var node = DeserializeCondition(group.ActivationConditionJson);
        if (node is null)
        {
            diagnostics.Add(new EvaluationDiagnostic(
                HostRuntimeDiagnosticCodes.RequirementGroupConditionInvalid,
                $"Requirement group '{group.GroupKey}' has invalid activation condition JSON and was treated as inactive.",
                group.GroupKey));
            return false;
        }

        var truth = _conditionEvaluator.Evaluate(node, conditionContext);
        if (truth == TruthValue.True)
            return true;
        if (truth == TruthValue.Unknown)
        {
            diagnostics.Add(new EvaluationDiagnostic(
                HostRuntimeDiagnosticCodes.RequirementGroupActivationUnknown,
                $"Requirement group '{group.GroupKey}' activation condition evaluated to Unknown and was treated as inactive.",
                group.GroupKey));
        }

        return false;
    }

    private static void ExpandBindingRequirements(
        IEnumerable<TestItemStandardBinding> bindings,
        ApplicabilityResolution applicability,
        List<EffectiveRequirement> requirements)
    {
        foreach (var binding in bindings)
        {
            var groupKey = binding.StandardId is not null
                ? $"Binding:{binding.StandardId.Value}"
                : $"Binding:{binding.StandardFamilyId!.Value}";

            foreach (var requirement in binding.ExtraParameterRequirements)
            {
                var isNotApplicable = IsTargetNotApplicable(
                    applicability.Decisions,
                    ApplicabilityTargetType.Parameter,
                    requirement.ParamName);

                requirements.Add(new EffectiveRequirement(
                    groupKey,
                    null,
                    RequirementGroupRole.Result,
                    requirement.ParamName,
                    requirement.IsRequired,
                    requirement.MissingPolicy,
                    requirement.DefaultValue,
                    requirement.SourcePreference,
                    isNotApplicable,
                    requirement.IsSealed,
                    requirement.SourcePrecedence,
                    requirement.IsEligibleAsCondition));
            }
        }
    }

    /// <summary>
    /// 对激活需求组声明的能力槽位进行提供者解析：
    /// 显式请求 &gt; 选中套餐行绑定 &gt; 买家 manual 控制输出 &gt; Binding 默认偏好 &gt; 唯一 Active 候选；
    /// 选中后把提供者作用域规则层加入计划（与已选标准/标准族层按键去重）。
    /// </summary>
    private async Task<Result<IReadOnlyList<CapabilityProviderDecision>>> ResolveCapabilityProvidersAsync(
        EvaluationRequest request,
        Buyer? buyer,
        PackageSelectionResolution packageSelections,
        IReadOnlyList<TestItemStandardBinding> bindings,
        IReadOnlyDictionary<string, object?> controlOutputs,
        IReadOnlyList<string> requiredCapabilities,
        List<LayerBuilder> layerBuilders,
        HashSet<string> seenLayerKeys,
        CancellationToken cancellationToken)
    {
        var decisions = new List<CapabilityProviderDecision>();

        foreach (var capability in requiredCapabilities)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var allProviders = (await _capabilityProviders.ListByCapabilityAsync(capability, cancellationToken))
                .GroupBy(provider => provider.ProviderReference, StringComparer.OrdinalIgnoreCase)
                .Select(group => group.First())
                .ToList();

            var candidateDecisions = allProviders
                .Select(provider => ToCandidateDecision(provider))
                .ToArray();

            var preference = FindCapabilityProviderPreference(
                capability,
                request,
                buyer,
                packageSelections,
                bindings,
                controlOutputs);
            if (preference.Error is not null)
                return Result<IReadOnlyList<CapabilityProviderDecision>>.Fail(preference.Error);

            CapabilityProviderDescriptor selected;
            string selectionSource;

            if (!string.IsNullOrWhiteSpace(preference.ProviderReference))
            {
                var rawReference = preference.ProviderReference!.Trim();
                if (!CapabilityProviderReference.TryParse(rawReference, out var kind, out var scopeKey))
                {
                    return CapabilityProviderFail(
                        HostErrorCodes.DomainRuleViolation,
                        $"Capability provider reference '{rawReference}' is invalid for capability '{capability}'.",
                        HostCapabilityProviderCodes.ProviderReferenceInvalid);
                }

                var normalizedReference = CapabilityProviderReference.Format(kind, scopeKey);
                selected = allProviders.FirstOrDefault(provider =>
                    string.Equals(provider.ProviderReference, normalizedReference, StringComparison.OrdinalIgnoreCase))!;
                if (selected is null)
                {
                    var provider = await _capabilityProviders.GetAsync(kind, scopeKey, cancellationToken);
                    if (provider is null)
                    {
                        return CapabilityProviderFail(
                            HostErrorCodes.DomainRuleViolation,
                            $"Capability provider '{normalizedReference}' was not found.",
                            HostCapabilityProviderCodes.ProviderNotFound);
                    }

                    return CapabilityProviderFail(
                        HostErrorCodes.DomainRuleViolation,
                        $"Capability provider '{normalizedReference}' does not declare capability '{capability}'.",
                        HostCapabilityProviderCodes.ProviderCapabilityMissing);
                }

                if (selected.Status != ScopeStatus.Active)
                {
                    return CapabilityProviderFail(
                        HostErrorCodes.DomainRuleViolation,
                        $"Capability provider '{selected.ProviderReference}' is not active (status: {selected.Status}).",
                        HostCapabilityProviderCodes.ProviderInactive);
                }

                if (string.IsNullOrWhiteSpace(selected.RuleSetReference))
                {
                    return CapabilityProviderFail(
                        HostErrorCodes.DomainRuleViolation,
                        $"Capability provider '{selected.ProviderReference}' has no configured rule set reference.",
                        HostCapabilityProviderCodes.ProviderRuleSetMissing);
                }

                selectionSource = preference.SelectionSource!;
            }
            else
            {
                var eligible = allProviders
                    .Where(provider =>
                        provider.Status == ScopeStatus.Active &&
                        !string.IsNullOrWhiteSpace(provider.RuleSetReference))
                    .ToList();

                if (eligible.Count == 0)
                {
                    var details = new List<string> { HostCapabilityProviderCodes.ProviderMissing };
                    details.AddRange(candidateDecisions.Select(candidate =>
                        $"{candidate.ProviderReference}:{candidate.RejectionReason ?? "NOT_ELIGIBLE"}"));
                    return Result<IReadOnlyList<CapabilityProviderDecision>>.Fail(
                        HostErrorCodes.MissingProducer,
                        $"Required capability '{capability}' has no active provider with a rule set reference.",
                        details);
                }

                if (eligible.Count > 1)
                {
                    var candidateRefs = eligible
                        .Select(provider => provider.ProviderReference)
                        .OrderBy(reference => reference, StringComparer.OrdinalIgnoreCase)
                        .ToArray();
                    return Result<IReadOnlyList<CapabilityProviderDecision>>.Fail(
                        HostErrorCodes.ConfigurationConflict,
                        $"Required capability '{capability}' has multiple active providers; configure an explicit/package/manual/binding selection or a unique provider.",
                        new[] { HostCapabilityProviderCodes.ProviderConflict }
                            .Concat(candidateRefs)
                            .ToArray());
                }

                selected = eligible[0];
                selectionSource = HostCapabilitySelectionSources.UniqueCandidate;
            }

            decisions.Add(new CapabilityProviderDecision(
                capability,
                selected.ProviderReference,
                selected.Kind,
                selected.ScopeKey,
                selected.RuleSetReference!.Trim(),
                selectionSource,
                candidateDecisions));

            AddCapabilityProviderLayer(selected, layerBuilders, seenLayerKeys);
        }

        return Result<IReadOnlyList<CapabilityProviderDecision>>.Ok(decisions);
    }

    /// <summary>按固定优先级链查找能力槽位的首选提供者引用；同一来源出现冲突时返回错误。</summary>
    private static ProviderPreference FindCapabilityProviderPreference(
        string capability,
        EvaluationRequest request,
        Buyer? buyer,
        PackageSelectionResolution packageSelections,
        IReadOnlyList<TestItemStandardBinding> bindings,
        IReadOnlyDictionary<string, object?> controlOutputs)
    {
        var explicitSelections = (request.CapabilitySelections ?? Array.Empty<CapabilitySelectionInput>())
            .Where(selection =>
                string.Equals(selection.Capability?.Trim(), capability, StringComparison.OrdinalIgnoreCase))
            .Select(selection => selection.ProviderReference?.Trim())
            .Where(reference => !string.IsNullOrWhiteSpace(reference))
            .Cast<string>()
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (explicitSelections.Count == 1)
            return ProviderPreference.Selected(explicitSelections[0], HostCapabilitySelectionSources.ExplicitRequest);
        if (explicitSelections.Count > 1)
        {
            return ProviderPreference.Failed(
                HostErrorCodes.ConfigurationConflict,
                $"Capability '{capability}' has conflicting explicit provider selections: {string.Join(", ", explicitSelections)}.",
                HostCapabilityProviderCodes.ProviderConflict);
        }

        var packageReferences = new List<string>();
        foreach (var decision in packageSelections.Decisions)
        {
            if (buyer is null || string.IsNullOrWhiteSpace(decision.PackageLineId))
                continue;

            var line = buyer.FindPackageLine(
                BuyerPackageId.Create(decision.PackageId),
                BuyerPackageLineId.Create(decision.PackageLineId));
            if (line is null)
                continue;

            packageReferences.AddRange(line.CapabilityBindings
                .Where(binding => string.Equals(binding.Capability, capability, StringComparison.OrdinalIgnoreCase))
                .Select(binding => binding.ProviderReference));
        }

        var distinctPackageReferences = packageReferences
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (distinctPackageReferences.Count == 1)
            return ProviderPreference.Selected(distinctPackageReferences[0], HostCapabilitySelectionSources.BuyerPackageLine);
        if (distinctPackageReferences.Count > 1)
        {
            return ProviderPreference.Failed(
                HostErrorCodes.ConfigurationConflict,
                $"Selected package lines declare conflicting providers for capability '{capability}': {string.Join(", ", distinctPackageReferences)}.",
                HostCapabilityProviderCodes.ProviderConflict);
        }

        var controlKey = HostCapabilityControlOutputs.ProviderKey(capability);
        if (controlOutputs.TryGetValue(controlKey, out var controlValue) && controlValue is not null)
        {
            if (controlValue is not string controlReference || string.IsNullOrWhiteSpace(controlReference))
            {
                return ProviderPreference.Failed(
                    HostErrorCodes.DomainRuleViolation,
                    $"Control output '{controlKey}' must be a non-empty provider reference string.",
                    HostCapabilityProviderCodes.ProviderControlOutputInvalid);
            }

            return ProviderPreference.Selected(
                controlReference.Trim(),
                HostCapabilitySelectionSources.BuyerManualControlOutput);
        }

        var bindingCandidates = new List<(TestItemStandardBinding Binding, CapabilityProviderBinding CapabilityBinding)>();
        foreach (var binding in bindings)
        {
            foreach (var capabilityBinding in binding.CapabilityBindings.Where(item =>
                         string.Equals(item.Capability, capability, StringComparison.OrdinalIgnoreCase)))
            {
                bindingCandidates.Add((binding, capabilityBinding));
            }
        }

        if (bindingCandidates.Count > 0)
        {
            var minPriority = bindingCandidates
                .Min(item => item.Binding.Priority ?? int.MaxValue);
            var bestReferences = bindingCandidates
                .Where(item => (item.Binding.Priority ?? int.MaxValue) == minPriority)
                .Select(item => item.CapabilityBinding.ProviderReference)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (bestReferences.Count == 1)
                return ProviderPreference.Selected(bestReferences[0], HostCapabilitySelectionSources.BindingDefault);

            return ProviderPreference.Failed(
                HostErrorCodes.ConfigurationConflict,
                $"Applicable bindings declare conflicting default providers for capability '{capability}': {string.Join(", ", bestReferences)}.",
                HostCapabilityProviderCodes.ProviderConflict);
        }

        return ProviderPreference.None();
    }

    private static CapabilityProviderCandidateDecision ToCandidateDecision(CapabilityProviderDescriptor provider)
    {
        var eligible = provider.Status == ScopeStatus.Active &&
                       !string.IsNullOrWhiteSpace(provider.RuleSetReference);
        var rejection = eligible
            ? null
            : provider.Status != ScopeStatus.Active
                ? HostCapabilityProviderCodes.ProviderInactive
                : HostCapabilityProviderCodes.ProviderRuleSetMissing;

        return new CapabilityProviderCandidateDecision(
            provider.ProviderReference,
            provider.Kind,
            provider.ScopeKey,
            provider.Status,
            provider.RuleSetReference,
            eligible,
            rejection);
    }

    private static void AddCapabilityProviderLayer(
        CapabilityProviderDescriptor provider,
        List<LayerBuilder> layerBuilders,
        HashSet<string> seenLayerKeys)
    {
        var scopeType = CapabilityProviderReference.ToRuleSetScopeType(provider.Kind);
        var layerKey = $"{scopeType}:{provider.ScopeKey}";
        if (!seenLayerKeys.Add(layerKey))
            return;

        var provided = provider.ProvidedParameters
            .Select(parameter => parameter.ParamName)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        var required = provider.ProvidedParameters
            .SelectMany(parameter => parameter.RequiredInputs)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        var metadata = provider.ProvidedParameters
            .Select(parameter => new ProviderMetadata(
                parameter.ParamName,
                parameter.IsDefaultProducer,
                parameter.Priority))
            .ToList();
        var sealedParameters = provider.ProvidedParameters
            .Where(parameter => parameter.IsSealed)
            .Select(parameter => parameter.ParamName)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        var hiddenParameters = provider.ProvidedParameters
            .Where(parameter => !parameter.IsEligibleAsCondition)
            .Select(parameter => parameter.ParamName)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        // 角色字段已移除：能力提供者层统一按前置阶段执行（Stage 20）。
        const int stage = 20;
        layerBuilders.Add(new LayerBuilder(
            layerKey,
            scopeType,
            provider.ScopeKey,
            provider.RuleSetReference!.Trim(),
            stage,
            false,
            provided,
            required,
            null,
            null,
            metadata,
            provider.SourcePriority ?? HostParameterSourcePriorities.StandardRule,
            sealedParameters,
            ParameterSourceKind.StandardRule,
            hiddenParameters));
    }

    private static Result<IReadOnlyList<CapabilityProviderDecision>> CapabilityProviderFail(
        string code,
        string message,
        string detail)
        => Result<IReadOnlyList<CapabilityProviderDecision>>.Fail(
            code,
            message,
            new[] { detail });

    private sealed record ProviderPreference(
        string? ProviderReference,
        string? SelectionSource,
        ApplicationError? Error)
    {
        public static ProviderPreference Selected(string providerReference, string source)
            => new(providerReference, source, null);

        public static ProviderPreference None()
            => new(null, null, null);

        public static ProviderPreference Failed(string code, string message, string detail)
            => new(null, null, new ApplicationError(code, message, new[] { detail }));
    }

    private static void AddScopeLayer<TScope>(
        IEnumerable<TScope> scopes,
        List<LayerBuilder> layerBuilders,
        HashSet<string> seenLayerKeys,
        Func<TScope, string?> ruleSetRefSelector,
        Func<TScope, string> scopeKeySelector,
        Func<TScope, IReadOnlyList<StandardParameterContribution>> contributionsSelector,
        RuleSetScopeType scopeType,
        Func<TScope, int?> sourcePrioritySelector)
    {
        foreach (var scope in scopes)
        {
            var ruleSetRef = ruleSetRefSelector(scope)?.Trim();
            if (string.IsNullOrWhiteSpace(ruleSetRef))
                continue;

            var scopeKey = scopeKeySelector(scope);
            var layerKey = $"{scopeType}:{scopeKey}";
            if (!seenLayerKeys.Add(layerKey))
                continue;

            var contributions = contributionsSelector(scope);
            var provided = contributions
                .Select(contribution => contribution.ParamName)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();
            var required = contributions
                .SelectMany(contribution => contribution.RequiredInputs)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();

            var metadata = contributions
                .Select(contribution => new ProviderMetadata(
                    contribution.ParamName,
                    contribution.IsDefaultProducer,
                    contribution.Priority))
                .ToList();
            var sealedParameters = contributions
                .Where(contribution => contribution.IsSealed)
                .Select(contribution => contribution.ParamName)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();
            var hiddenParameters = contributions
                .Where(contribution => !contribution.IsEligibleAsCondition)
                .Select(contribution => contribution.ParamName)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();

            // 角色字段已移除：标准/标准族层统一按普通规则层阶段执行（Stage 40）。
            const int stage = 40;
            layerBuilders.Add(new LayerBuilder(
                layerKey,
                scopeType,
                scopeKey,
                ruleSetRef,
                stage,
                false,
                provided,
                required,
                null,
                null,
                metadata,
                sourcePrioritySelector(scope) ?? HostParameterSourcePriorities.StandardRule,
                sealedParameters,
                ParameterSourceKind.StandardRule,
                hiddenParameters));
        }
    }

    private static List<DependencyError> BuildDependencies(
        IReadOnlyList<LayerBuilder> layers,
        IReadOnlyDictionary<string, object?> inputs,
        IReadOnlyDictionary<string, object?> controlOutputs,
        HashSet<string> hiddenRequirementParameters)
    {
        var available = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var key in inputs.Keys)
            available.Add(key);
        foreach (var key in controlOutputs.Keys)
        {
            if (!key.StartsWith(HostCapabilityControlOutputs.ProviderPrefix, StringComparison.OrdinalIgnoreCase))
                available.Add(key);
        }

        var providerMap = new Dictionary<string, List<ProviderCandidate>>(StringComparer.OrdinalIgnoreCase);
        foreach (var layer in layers)
        {
            foreach (var metadata in layer.ProviderMetadata)
            {
                if (!providerMap.TryGetValue(metadata.ParamName, out var candidates))
                {
                    candidates = new List<ProviderCandidate>();
                    providerMap[metadata.ParamName] = candidates;
                }

                if (candidates.All(candidate => !string.Equals(
                        candidate.LayerKey,
                        layer.LayerKey,
                        StringComparison.OrdinalIgnoreCase)))
                {
                    candidates.Add(new ProviderCandidate(
                        layer.LayerKey,
                        metadata.IsDefaultProducer,
                        metadata.Priority));
                }
            }
        }

        var errors = new List<DependencyError>();
        foreach (var layer in layers)
        {
            foreach (var requiredInput in layer.RequiredInputs)
            {
                if (hiddenRequirementParameters.Contains(requiredInput))
                {
                    errors.Add(new DependencyError(
                        HostErrorCodes.ConfigurationConflict,
                        $"[{HostConditionVisibilityCodes.NotEligibleAsCondition}] Layer '{layer.LayerKey}' requires input '{requiredInput}', which is marked not eligible as condition by requirement configuration."));
                    continue;
                }

                if (available.Contains(requiredInput))
                    continue;

                if (!providerMap.TryGetValue(requiredInput, out var candidates))
                {
                    errors.Add(new DependencyError(
                        HostErrorCodes.MissingProducer,
                        $"Layer '{layer.LayerKey}' requires input '{requiredInput}', which is not supplied by request inputs or any plan layer."));
                    continue;
                }

                var eligible = candidates
                    .Where(candidate => !string.Equals(
                        candidate.LayerKey,
                        layer.LayerKey,
                        StringComparison.OrdinalIgnoreCase))
                    .ToList();
                if (eligible.Count == 0)
                {
                    errors.Add(new DependencyError(
                        HostErrorCodes.MissingProducer,
                        $"Layer '{layer.LayerKey}' requires input '{requiredInput}', which is only declared by itself."));
                    continue;
                }

                var defaults = eligible.Where(candidate => candidate.IsDefaultProducer).ToList();
                var pool = defaults.Count > 0 ? defaults : eligible;
                var bestPriority = pool.Min(candidate => candidate.Priority ?? int.MaxValue);
                var best = pool
                    .Where(candidate => (candidate.Priority ?? int.MaxValue) == bestPriority)
                    .ToList();
                if (best.Select(candidate => candidate.LayerKey).Distinct(StringComparer.OrdinalIgnoreCase).Count() > 1)
                {
                    errors.Add(new DependencyError(
                        HostErrorCodes.ConfigurationConflict,
                        $"Input '{requiredInput}' has multiple competing providers for layer '{layer.LayerKey}': {string.Join(", ", best.Select(candidate => candidate.LayerKey))}."));
                    continue;
                }

                var providerLayer = layers.FirstOrDefault(candidate =>
                    string.Equals(candidate.LayerKey, best[0].LayerKey, StringComparison.OrdinalIgnoreCase));
                if (providerLayer is not null &&
                    providerLayer.HiddenConditionParameters.Any(hidden =>
                        string.Equals(hidden, requiredInput, StringComparison.OrdinalIgnoreCase)))
                {
                    errors.Add(new DependencyError(
                        HostErrorCodes.ConfigurationConflict,
                        $"[{HostConditionVisibilityCodes.NotEligibleAsCondition}] Layer '{layer.LayerKey}' requires input '{requiredInput}', but provider layer '{providerLayer.LayerKey}' marks it not eligible as condition."));
                    continue;
                }

                layer.Dependencies.Add(best[0].LayerKey);
            }
        }

        return errors;
    }

    private static IReadOnlyList<EvaluationPlanLayer>? TopologicalSort(IReadOnlyList<LayerBuilder> layers)
    {
        var byKey = layers.ToDictionary(layer => layer.LayerKey, StringComparer.OrdinalIgnoreCase);
        var indegree = layers.ToDictionary(
            layer => layer.LayerKey,
            layer => layer.Dependencies
                .Where(dependency => byKey.ContainsKey(dependency))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Count(),
            StringComparer.OrdinalIgnoreCase);
        var dependents = layers.ToDictionary(
            layer => layer.LayerKey,
            _ => new List<string>(),
            StringComparer.OrdinalIgnoreCase);
        foreach (var layer in layers)
        {
            foreach (var dependency in layer.Dependencies.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (dependents.TryGetValue(dependency, out var list))
                    list.Add(layer.LayerKey);
            }
        }

        var ready = layers
            .Where(layer => indegree[layer.LayerKey] == 0)
            .OrderBy(layer => layer.Stage)
            .ThenBy(layer => layer.ScopeType)
            .ThenBy(layer => layer.ScopeKey, StringComparer.OrdinalIgnoreCase)
            .ThenBy(layer => layer.LayerKey, StringComparer.OrdinalIgnoreCase)
            .Select(layer => layer.LayerKey)
            .ToList();

        var orderedKeys = new List<string>();
        while (ready.Count > 0)
        {
            var key = ready[0];
            ready.RemoveAt(0);
            orderedKeys.Add(key);

            foreach (var dependentKey in dependents[key].Distinct(StringComparer.OrdinalIgnoreCase))
            {
                indegree[dependentKey]--;
                if (indegree[dependentKey] == 0)
                {
                    ready.Add(dependentKey);
                    ready.Sort(CompareLayerKeys);
                }
            }
        }

        if (orderedKeys.Count != layers.Count)
            return null;

        return orderedKeys
            .Select((key, index) =>
            {
                var builder = byKey[key];
                return new EvaluationPlanLayer(
                    builder.LayerKey,
                    builder.ScopeType,
                    builder.ScopeKey,
                    builder.RuleSetReference,
                    builder.Stage,
                    builder.IsControlLayer,
                    builder.Dependencies.OrderBy(dependency => dependency, StringComparer.OrdinalIgnoreCase).ToArray(),
                    builder.ProvidedParameters,
                    builder.RequiredInputs,
                    builder.PackageId,
                    builder.PackageLineId,
                    index)
                {
                    SourcePriority = builder.SourcePriority,
                    SourceKind = builder.SourceKind,
                    SealedParameters = builder.SealedParameters,
                    HiddenConditionParameters = builder.HiddenConditionParameters
                };
            })
            .ToArray();

        int CompareLayerKeys(string leftKey, string rightKey)
        {
            var left = byKey[leftKey];
            var right = byKey[rightKey];
            var compare = left.Stage.CompareTo(right.Stage);
            if (compare != 0)
                return compare;
            compare = left.ScopeType.CompareTo(right.ScopeType);
            if (compare != 0)
                return compare;
            compare = StringComparer.OrdinalIgnoreCase.Compare(left.ScopeKey, right.ScopeKey);
            if (compare != 0)
                return compare;
            return StringComparer.OrdinalIgnoreCase.Compare(left.LayerKey, right.LayerKey);
        }
    }

    private static bool IsTargetNotApplicable(
        IReadOnlyList<ApplicabilityDecision> decisions,
        ApplicabilityTargetType targetType,
        string targetKey)
    {
        return decisions.Any(decision =>
            decision.TargetType == targetType &&
            string.Equals(decision.TargetKey, targetKey, StringComparison.OrdinalIgnoreCase) &&
            decision.Outcome == ApplicabilityDecisionOutcome.NotApplicable);
    }

    private static ConditionNode? DeserializeCondition(string conditionJson)
    {
        try
        {
            return JsonSerializer.Deserialize<ConditionNode>(conditionJson, CoreRuleSetJson.Options);
        }
        catch (JsonException)
        {
            return null;
        }
        catch (NotSupportedException)
        {
            return null;
        }
    }

    private static List<StandardId> ParseStandardIds(IReadOnlyList<string>? rawStandardIds)
    {
        var result = new List<StandardId>();
        var seen = new HashSet<StandardId>();
        if (rawStandardIds is null)
            return result;

        foreach (var raw in rawStandardIds)
        {
            var id = StandardId.Create(raw);
            if (seen.Add(id))
                result.Add(id);
        }

        return result;
    }

    private static IReadOnlyList<string> ProvidedParameterList(IEnumerable<string>? parameters)
    {
        if (parameters is null)
            return Array.Empty<string>();

        return parameters
            .Where(parameter => !string.IsNullOrWhiteSpace(parameter))
            .Select(parameter => parameter.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    private static Result<ControlLayerResolution> FailControl(string code, string message)
        => Result<ControlLayerResolution>.Fail(code, message);

    private static Result<EvaluationPlanSnapshot> FailPlan(string code, string message, IReadOnlyList<string>? details = null)
        => Result<EvaluationPlanSnapshot>.Fail(code, message, details);

    private sealed record ProviderMetadata(string ParamName, bool IsDefaultProducer, int? Priority);

    private sealed record ProviderCandidate(string LayerKey, bool IsDefaultProducer, int? Priority);

    private sealed record DependencyError(string Code, string Message);

    private sealed class LayerBuilder
    {
        public LayerBuilder(
            string layerKey,
            RuleSetScopeType scopeType,
            string scopeKey,
            string ruleSetReference,
            int stage,
            bool isControlLayer,
            IReadOnlyList<string> providedParameters,
            IReadOnlyList<string> requiredInputs,
            string? packageId,
            string? packageLineId,
            IReadOnlyList<ProviderMetadata> providerMetadata,
            int sourcePriority = 0,
            IReadOnlyList<string>? sealedParameters = null,
            ParameterSourceKind sourceKind = ParameterSourceKind.StandardRule,
            IReadOnlyList<string>? hiddenConditionParameters = null)
        {
            LayerKey = layerKey;
            ScopeType = scopeType;
            ScopeKey = scopeKey;
            RuleSetReference = ruleSetReference;
            Stage = stage;
            IsControlLayer = isControlLayer;
            ProvidedParameters = providedParameters;
            RequiredInputs = requiredInputs;
            PackageId = packageId;
            PackageLineId = packageLineId;
            ProviderMetadata = providerMetadata;
            SourcePriority = sourcePriority;
            SealedParameters = sealedParameters ?? Array.Empty<string>();
            SourceKind = sourceKind;
            HiddenConditionParameters = hiddenConditionParameters ?? Array.Empty<string>();
        }

        public string LayerKey { get; }
        public RuleSetScopeType ScopeType { get; }
        public string ScopeKey { get; }
        public string RuleSetReference { get; }
        public int Stage { get; }
        public bool IsControlLayer { get; }
        public IReadOnlyList<string> ProvidedParameters { get; }
        public IReadOnlyList<string> RequiredInputs { get; }
        public string? PackageId { get; }
        public string? PackageLineId { get; }
        public IReadOnlyList<ProviderMetadata> ProviderMetadata { get; }
        public int SourcePriority { get; }
        public IReadOnlyList<string> SealedParameters { get; }
        public ParameterSourceKind SourceKind { get; }
        public IReadOnlyList<string> HiddenConditionParameters { get; }
        public List<string> Dependencies { get; } = new();
    }
}
