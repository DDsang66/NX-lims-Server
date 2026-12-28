using System.Text.Json;
using OdmNx.Host.Application.Contracts;
using OdmNx.Host.Application.Exchange;
using OdmNx.Host.Application.Interfaces;
using OdmNx.Host.Application.Orchestration;
using OdmNx.Host.Domain.Aggregates.Buyers;
using OdmNx.Host.Domain.Aggregates.ParameterScopes;
using OdmNx.Host.Domain.Aggregates.TestItems;
using OdmNx.Host.Domain.Enums;
using OdmNx.Host.Domain.Primitives;
using OdmNx.Host.Domain.ValueObjects;
using OdmNx.ParamEngine.Application.Contracts;
using OdmNx.ParamEngine.Core.Evaluation;
using OdmNx.ParamEngine.Core.Expressions;

namespace OdmNx.Host.Application.Services;

/// <summary>
/// 运行时输入契约服务：
/// 1) 仅凭 TestItem/Standard/Buyer 自动解析套餐与适用性；
/// 2) 只读试算控制层，计算需求组激活状态与所需能力；
/// 3) 复用静态 InputContract 分析结果，返回当前待填写的 Condition Context 字段与待选择项。
/// 全程不写运行记录、不修改任何配置。
/// </summary>
public sealed class RuntimeInputContractService : IRuntimeInputContractService
{
    private readonly ITestItemRepository _testItems;
    private readonly IStandardRepository _standards;
    private readonly IStandardFamilyRepository _standardFamilies;
    private readonly IBuyerRepository _buyers;
    private readonly IEvaluationInputContractService _inputContracts;
    private readonly IPackageSelectionResolver _packageSelectionResolver;
    private readonly IApplicabilityResolver _applicabilityResolver;
    private readonly IEvaluationPlanResolver _planResolver;
    private readonly IEvaluationOrchestrator _orchestrator;
    private readonly IParamEngineRuntime _runtime;
    private readonly IConditionEvaluator _conditionEvaluator;
    private readonly ICapabilityProviderCatalog _capabilityProviders;

    /// <summary>注入只读配置仓储、静态输入契约服务与运行时解析组件。</summary>
    public RuntimeInputContractService(
        ITestItemRepository testItems,
        IStandardRepository standards,
        IStandardFamilyRepository standardFamilies,
        IBuyerRepository buyers,
        IEvaluationInputContractService inputContracts,
        IPackageSelectionResolver packageSelectionResolver,
        IApplicabilityResolver applicabilityResolver,
        IEvaluationPlanResolver planResolver,
        IEvaluationOrchestrator orchestrator,
        IParamEngineRuntime runtime,
        IConditionEvaluator conditionEvaluator,
        ICapabilityProviderCatalog capabilityProviders)
    {
        _testItems = testItems ?? throw new ArgumentNullException(nameof(testItems));
        _standards = standards ?? throw new ArgumentNullException(nameof(standards));
        _standardFamilies = standardFamilies ?? throw new ArgumentNullException(nameof(standardFamilies));
        _buyers = buyers ?? throw new ArgumentNullException(nameof(buyers));
        _inputContracts = inputContracts ?? throw new ArgumentNullException(nameof(inputContracts));
        _packageSelectionResolver = packageSelectionResolver ?? throw new ArgumentNullException(nameof(packageSelectionResolver));
        _applicabilityResolver = applicabilityResolver ?? throw new ArgumentNullException(nameof(applicabilityResolver));
        _planResolver = planResolver ?? throw new ArgumentNullException(nameof(planResolver));
        _orchestrator = orchestrator ?? throw new ArgumentNullException(nameof(orchestrator));
        _runtime = runtime ?? throw new ArgumentNullException(nameof(runtime));
        _conditionEvaluator = conditionEvaluator ?? throw new ArgumentNullException(nameof(conditionEvaluator));
        _capabilityProviders = capabilityProviders ?? throw new ArgumentNullException(nameof(capabilityProviders));
    }

    /// <inheritdoc />
    public async Task<Result<RuntimeInputContractV1>> GetAsync(
        RuntimeInputContractRequestV1 request,
        CancellationToken cancellationToken = default)
    {
        if (request is null)
            return Fail(HostErrorCodes.InvalidRequest, "Runtime input contract request is required.");

        if (!string.Equals(
                request.ContractVersion?.Trim(),
                HostRuntimeInputContract.CurrentVersion,
                StringComparison.Ordinal))
        {
            return Fail(
                HostErrorCodes.InvalidRequest,
                $"Unsupported runtime input contract contractVersion '{request.ContractVersion}'; expected '{HostRuntimeInputContract.CurrentVersion}'.");
        }

        try
        {
            var testItemId = TestItemId.Create(request.TestItemId);
            var testItem = await _testItems.GetByIdAsync(testItemId, cancellationToken);
            if (testItem is null)
                return Fail(HostErrorCodes.NotFound, $"Test item '{testItemId.Value}' was not found.");

            var standardIds = new List<StandardId>();
            var seenStandards = new HashSet<StandardId>();
            foreach (var rawStandardId in request.StandardIds ?? Array.Empty<string>())
            {
                var standardId = StandardId.Create(rawStandardId);
                if (!seenStandards.Add(standardId))
                    continue;

                var standard = await _standards.GetByIdAsync(standardId, cancellationToken);
                if (standard is null)
                    return Fail(HostErrorCodes.NotFound, $"Standard '{standardId.Value}' was not found.");
                standardIds.Add(standardId);
            }

            var families = new Dictionary<StandardFamilyId, StandardFamily>();
            foreach (var standardId in standardIds)
            {
                var standard = await _standards.GetByIdAsync(standardId, cancellationToken);
                var familyId = standard?.FamilyId;
                if (familyId is null || families.ContainsKey(familyId))
                    continue;
                var family = await _standardFamilies.GetByIdAsync(familyId, cancellationToken);
                if (family is null)
                    return Fail(HostErrorCodes.NotFound, $"Standard family '{familyId.Value}' was not found.");
                families[familyId] = family;
            }

            Buyer? buyer = null;
            if (!string.IsNullOrWhiteSpace(request.BuyerId))
            {
                var buyerId = BuyerId.Create(request.BuyerId);
                buyer = await _buyers.GetByIdAsync(buyerId, cancellationToken);
                if (buyer is null)
                    return Fail(HostErrorCodes.NotFound, $"Buyer '{buyerId.Value}' was not found.");
            }

            var inputs = CopyInputs(request.Inputs);
            var evalRequest = new EvaluationRequest
            {
                TestItemId = testItemId.Value,
                StandardIds = standardIds.Select(id => id.Value).ToArray(),
                BuyerId = request.BuyerId,
                Inputs = inputs,
                PackageSelections = (request.PackageSelections ?? Array.Empty<EvaluationExchangePackageSelectionInputV1>())
                    .Where(item => item is not null)
                    .Select(item => new PackageSelectionInput(item.PackageId, item.LineId))
                    .ToArray(),
                CapabilitySelections = (request.CapabilitySelections ?? Array.Empty<EvaluationExchangeCapabilitySelectionInputV1>())
                    .Where(item => item is not null)
                    .Select(item => new CapabilitySelectionInput(item.Capability, item.ProviderReference))
                    .ToArray(),
                TraceLevel = EvaluationTraceLevel.None
            };

            var selectionRequirements = new List<RuntimeSelectionRequirementV1>();
            var runtimeDiagnostics = new List<EvaluationDiagnostic>();
            var controlOutputs = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
            var applicabilityDecisions = new List<ApplicabilityDecision>();
            EvaluationOutcome? applicabilityOutcome = null;
            var selectedCapabilityReferences = new List<EvaluationExchangeCapabilitySelectionInputV1>();
            PackageSelectionResolution effectivePackages = new(Array.Empty<PackageSelectionDecision>(), Array.Empty<EvaluationDiagnostic>());
            ApplicationError? previewError = null;
            var previewFailed = false;
            var packageResolved = false;

            var packageResult = await _packageSelectionResolver.ResolveAsync(evalRequest, cancellationToken);
            if (packageResult.IsFailure)
            {
                var packageError = packageResult.Error!;
                if (packageError.Code != HostErrorCodes.ConfigurationConflict)
                    return Result<RuntimeInputContractV1>.Fail(packageError);

                var packageOptions = BuildPackageOptions(buyer, testItemId, standardIds, families.Keys.ToHashSet());
                selectionRequirements.Add(new RuntimeSelectionRequirementV1(
                    RuntimeSelectionRequirementKind.PackageSelection,
                    testItemId.Value,
                    packageError.Message,
                    packageOptions));
                runtimeDiagnostics.Add(new EvaluationDiagnostic(
                    HostRuntimeInputContractDiagnosticCodes.PackageSelectionRequired,
                    packageError.Message,
                    testItemId.Value));
            }
            else
            {
                packageResolved = true;
                var packageResolution = packageResult.Value!;
                effectivePackages = packageResolution;
                runtimeDiagnostics.AddRange(packageResolution.Diagnostics);
                if ((request.PackageSelections is null || request.PackageSelections.Count == 0) &&
                    packageResolution.Decisions.Count > 0)
                {
                    evalRequest = evalRequest with
                    {
                        PackageSelections = packageResolution.Decisions
                            .Select(decision => new PackageSelectionInput(decision.PackageId, decision.PackageLineId))
                            .ToArray()
                    };
                }

                var previewResult = await _orchestrator.PreviewPlanAsync(evalRequest, cancellationToken);
                if (previewResult.IsSuccess)
                {
                    var preview = previewResult.Value!;
                    applicabilityOutcome = preview.Outcome;
                    applicabilityDecisions = preview.ApplicabilityDecisions.ToList();
                    controlOutputs = new Dictionary<string, object?>(preview.ControlOutputs, StringComparer.OrdinalIgnoreCase);
                    runtimeDiagnostics.AddRange(preview.Diagnostics);
                    selectedCapabilityReferences = preview.Plan.CapabilityProviderDecisions
                        .Where(decision =>
                            !string.IsNullOrWhiteSpace(decision.Capability) &&
                            !string.IsNullOrWhiteSpace(decision.SelectedProviderReference))
                        .Select(decision => new EvaluationExchangeCapabilitySelectionInputV1(
                            decision.Capability,
                            decision.SelectedProviderReference!))
                        .ToList();
                }
                else if (previewResult.Error!.Code is HostErrorCodes.InvalidRequest or HostErrorCodes.NotFound)
                {
                    return Result<RuntimeInputContractV1>.Fail(previewResult.Error);
                }
                else
                {
                    previewFailed = true;
                    previewError = previewResult.Error;
                    runtimeDiagnostics.Add(new EvaluationDiagnostic(
                        HostRuntimeInputContractDiagnosticCodes.ResolutionBlocked,
                        previewError.Message,
                        previewError.Details.FirstOrDefault()));

                    var fallback = await TryResolveControlFallbackAsync(evalRequest, effectivePackages, cancellationToken);
                    if (fallback.Applicability is not null)
                    {
                        applicabilityOutcome = fallback.Applicability.Outcome;
                        applicabilityDecisions = fallback.Applicability.Decisions.ToList();
                    }
                    controlOutputs = fallback.ControlOutputs;
                    runtimeDiagnostics.AddRange(fallback.Diagnostics);
                }
            }

            var staticPackageSelections = effectivePackages.Decisions.Count > 0
                ? effectivePackages.Decisions
                    .Select(decision => new EvaluationExchangePackageSelectionInputV1(decision.PackageId, decision.PackageLineId))
                    .ToArray()
                : (request.PackageSelections ?? Array.Empty<EvaluationExchangePackageSelectionInputV1>())
                    .Where(item => item is not null)
                    .ToArray();

            var capabilitySelections = MergeCapabilitySelections(request.CapabilitySelections, selectedCapabilityReferences);
            var staticResult = await _inputContracts.GetAsync(new EvaluationInputContractRequestV1
            {
                TestItemId = testItemId.Value,
                StandardIds = standardIds.Select(id => id.Value).ToArray(),
                BuyerId = request.BuyerId,
                PackageSelections = staticPackageSelections,
                CapabilitySelections = capabilitySelections
            }, cancellationToken);
            if (staticResult.IsFailure)
                return Result<RuntimeInputContractV1>.Fail(staticResult.Error!);

            var staticContract = staticResult.Value!;
            var staticGroups = staticContract.RequirementGroups
                .GroupBy(group => group.GroupKey, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(group => group.Key, group => group.First(), StringComparer.OrdinalIgnoreCase);
            var conditionValues = RuntimeConditionContextBuilder.Build(evalRequest, effectivePackages, controlOutputs);
            var conditionContext = new ConditionContext(conditionValues);

            var requirementGroups = new List<RuntimeRequirementGroupV1>();
            var activeRequirementGroups = new List<string>();
            foreach (var group in testItem.RequirementGroups)
            {
                var isNotApplicable = applicabilityDecisions.Any(decision =>
                    decision.TargetType == ApplicabilityTargetType.RequirementGroup &&
                    decision.Outcome == ApplicabilityDecisionOutcome.NotApplicable &&
                    string.Equals(decision.TargetKey, group.GroupKey, StringComparison.OrdinalIgnoreCase));

                var activationStatus = ResolveGroupActivationStatus(group, isNotApplicable, conditionContext, _conditionEvaluator);
                if (activationStatus == RuntimeRequirementGroupActivationStatus.Active)
                    activeRequirementGroups.Add(group.GroupKey);

                staticGroups.TryGetValue(group.GroupKey, out var staticGroup);
                var conditionInputs = staticGroup?.ConditionInputs
                    ?? Array.Empty<string>();
                var requirementParams = staticGroup?.RequirementParams
                    ?? group.Requirements.Select(requirement => requirement.ParamName).ToArray();

                requirementGroups.Add(new RuntimeRequirementGroupV1(
                    group.GroupKey,
                    group.DisplayName,
                    group.Role,
                    activationStatus,
                    group.ActivationConditionJson,
                    conditionInputs.ToArray(),
                    requirementParams.ToArray(),
                    group.RequiredCapabilities.ToArray()));
            }

            if (previewFailed && previewError is not null && IsCapabilityFailure(previewError))
            {
                await AddCapabilitySelectionRequirementsAsync(
                    testItem,
                    requirementGroups,
                    buyer,
                    effectivePackages,
                    request,
                    controlOutputs,
                    selectionRequirements,
                    runtimeDiagnostics,
                    cancellationToken);
            }

            var staticByPath = staticContract.Fields
                .GroupBy(field => field.Path, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(group => group.Key, group => group.First(), StringComparer.OrdinalIgnoreCase);
            var runtimeFields = staticContract.Fields
                .Select(field => MapField(field, staticByPath, inputs, request.BuyerId))
                .ToArray();
            var pendingInputs = runtimeFields
                .Where(field => field.NeedsInput)
                .Select(field => field.InputPath)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();

            var externalDiagnostics = staticContract.Diagnostics
                .Concat(runtimeDiagnostics.Select(ToExternalDiagnostic))
                .GroupBy(diagnostic => $"{diagnostic.Code}|{diagnostic.Target}|{diagnostic.Message}", StringComparer.Ordinal)
                .Select(group => group.First())
                .OrderBy(diagnostic => diagnostic.Code, StringComparer.Ordinal)
                .ThenBy(diagnostic => diagnostic.Target ?? string.Empty, StringComparer.OrdinalIgnoreCase)
                .ThenBy(diagnostic => diagnostic.Message, StringComparer.Ordinal)
                .ToArray();

            RuntimeInputContractStatus status;
            if (applicabilityOutcome == EvaluationOutcome.NotApplicable)
                status = RuntimeInputContractStatus.NotApplicable;
            else if (selectionRequirements.Count > 0)
                status = RuntimeInputContractStatus.RequiresSelection;
            else if (pendingInputs.Length > 0)
                status = RuntimeInputContractStatus.RequiresInput;
            else if (previewFailed || !packageResolved)
                status = RuntimeInputContractStatus.Blocked;
            else
                status = RuntimeInputContractStatus.Resolved;

            var contract = new RuntimeInputContractV1
            {
                ContractVersion = HostRuntimeInputContract.CurrentVersion,
                TestItemId = testItemId.Value,
                BuyerId = request.BuyerId,
                StandardIds = standardIds.Select(id => id.Value).ToArray(),
                ResolutionStatus = status,
                ApplicabilityOutcome = applicabilityOutcome,
                RuleSetReferences = staticContract.RuleSetReferences.ToArray(),
                PackageSelections = effectivePackages.Decisions
                    .Select(decision => new RuntimePackageSelectionV1(
                        decision.PackageId,
                        decision.PackageVersion,
                        decision.PackageLineId,
                        decision.MenuName,
                        decision.RuleSetRef,
                        decision.Priority,
                        decision.IsDefault,
                        decision.SelectedBy,
                        decision.TestItemId))
                    .ToArray(),
                ControlOutputs = new Dictionary<string, object?>(controlOutputs, StringComparer.OrdinalIgnoreCase),
                ActiveRequirementGroups = activeRequirementGroups.ToArray(),
                RequirementGroups = requirementGroups,
                Fields = runtimeFields,
                PendingInputs = pendingInputs,
                SelectionRequirements = selectionRequirements,
                Diagnostics = externalDiagnostics
            };

            return Result<RuntimeInputContractV1>.Ok(contract);
        }
        catch (DomainException ex)
        {
            return Fail(HostErrorCodes.InvalidRequest, ex.Message, ex.Code);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            return Fail(HostErrorCodes.InternalError, $"Runtime input contract resolution failed: {ex.Message}", ex.GetType().Name);
        }
    }

    private async Task<ControlFallbackResult> TryResolveControlFallbackAsync(
        EvaluationRequest request,
        PackageSelectionResolution packages,
        CancellationToken cancellationToken)
    {
        var result = new ControlFallbackResult();
        try
        {
            var applicabilityResult = await _applicabilityResolver.ResolveAsync(request, packages, cancellationToken);
            if (applicabilityResult.IsFailure)
            {
                result.Diagnostics.Add(ToDiagnostic(applicabilityResult.Error!));
                return result;
            }

            result.Applicability = applicabilityResult.Value!;
            result.Diagnostics.AddRange(result.Applicability.Diagnostics);
            if (result.Applicability.Outcome == EvaluationOutcome.NotApplicable)
                return result;

            var controlResult = await _planResolver.ResolveControlLayersAsync(
                request,
                packages,
                result.Applicability,
                cancellationToken);
            if (controlResult.IsFailure)
            {
                result.Diagnostics.Add(ToDiagnostic(controlResult.Error!));
                return result;
            }

            result.Diagnostics.AddRange(controlResult.Value!.Diagnostics);
            foreach (var layer in controlResult.Value!.Layers)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (string.IsNullOrWhiteSpace(layer.RuleSetReference))
                    continue;

                var conditions = RuntimeConditionContextBuilder.Build(request, packages, result.ControlOutputs);
                var coreRequest = new ParamEvaluationRequest
                {
                    TestItemId = request.TestItemId,
                    StandardIds = request.StandardIds,
                    BuyerCode = request.BuyerId,
                    Conditions = conditions,
                    RuleSetVersion = layer.RuleSetReference,
                    TraceLevel = EvaluationTraceLevel.None
                };
                var evaluation = await _runtime.EvaluateAsync(coreRequest, cancellationToken);
                foreach (var pair in evaluation.Parameters)
                {
                    if (!result.ControlPriorities.TryGetValue(pair.Key, out var priority) ||
                        layer.SourcePriority >= priority)
                    {
                        result.ControlOutputs[pair.Key] = pair.Value;
                        result.ControlPriorities[pair.Key] = layer.SourcePriority;
                    }
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            result.Diagnostics.Add(new EvaluationDiagnostic(
                HostRuntimeInputContractDiagnosticCodes.ControlLayerEvaluationFailed,
                $"Control layer evaluation failed while building runtime input contract: {ex.Message}"));
        }

        return result;
    }

    private async Task AddCapabilitySelectionRequirementsAsync(
        TestItem testItem,
        IReadOnlyList<RuntimeRequirementGroupV1> groups,
        Buyer? buyer,
        PackageSelectionResolution packages,
        RuntimeInputContractRequestV1 request,
        IReadOnlyDictionary<string, object?> controlOutputs,
        List<RuntimeSelectionRequirementV1> requirements,
        List<EvaluationDiagnostic> diagnostics,
        CancellationToken cancellationToken)
    {
        var activeGroupKeys = groups
            .Where(group => group.ActivationStatus == RuntimeRequirementGroupActivationStatus.Active)
            .Select(group => group.GroupKey)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var requiredCapabilities = testItem.RequirementGroups
            .Where(group => activeGroupKeys.Contains(group.GroupKey))
            .SelectMany(group => group.RequiredCapabilities)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        foreach (var capability in requiredCapabilities)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if ((request.CapabilitySelections ?? Array.Empty<EvaluationExchangeCapabilitySelectionInputV1>())
                .Any(selection => selection is not null &&
                    string.Equals(selection.Capability, capability, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            if (PackageLineResolvesCapability(buyer, packages, capability))
                continue;

            if (controlOutputs.TryGetValue(HostCapabilityControlOutputs.ProviderKey(capability), out var controlValue) &&
                controlValue is string controlReference &&
                !string.IsNullOrWhiteSpace(controlReference))
            {
                continue;
            }

            var providers = (await _capabilityProviders.ListByCapabilityAsync(capability, cancellationToken))
                .Where(provider =>
                    provider.Status == ScopeStatus.Active &&
                    !string.IsNullOrWhiteSpace(provider.RuleSetReference))
                .GroupBy(provider => provider.ProviderReference, StringComparer.OrdinalIgnoreCase)
                .Select(group => group.First())
                .OrderBy(provider => provider.ProviderReference, StringComparer.OrdinalIgnoreCase)
                .ToList();
            if (providers.Count <= 1)
                continue;

            var options = providers
                .Select(provider => new RuntimeSelectionOptionV1(provider.ProviderReference, null, provider.Name))
                .ToArray();
            var message = $"Capability '{capability}' has multiple active providers; select one provider.";
            requirements.Add(new RuntimeSelectionRequirementV1(
                RuntimeSelectionRequirementKind.CapabilityProvider,
                capability,
                message,
                options));
            diagnostics.Add(new EvaluationDiagnostic(
                HostRuntimeInputContractDiagnosticCodes.CapabilitySelectionRequired,
                message,
                capability));
        }
    }

    private static RuntimeRequirementGroupActivationStatus ResolveGroupActivationStatus(
        RequirementGroup group,
        bool isNotApplicable,
        ConditionContext context,
        IConditionEvaluator evaluator)
    {
        if (isNotApplicable)
            return RuntimeRequirementGroupActivationStatus.NotApplicable;
        if (string.IsNullOrWhiteSpace(group.ActivationConditionJson))
            return RuntimeRequirementGroupActivationStatus.Active;

        try
        {
            var node = JsonSerializer.Deserialize<ConditionNode>(group.ActivationConditionJson, CoreRuleSetJson.Options);
            if (node is null)
                return RuntimeRequirementGroupActivationStatus.Unknown;

            var truth = evaluator.Evaluate(node, context);
            return truth switch
            {
                TruthValue.True => RuntimeRequirementGroupActivationStatus.Active,
                TruthValue.False => RuntimeRequirementGroupActivationStatus.Inactive,
                _ => RuntimeRequirementGroupActivationStatus.Unknown
            };
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException or InvalidOperationException)
        {
            return RuntimeRequirementGroupActivationStatus.Unknown;
        }
    }

    private static RuntimeInputFieldV1 MapField(
        EvaluationInputFieldV1 field,
        IReadOnlyDictionary<string, EvaluationInputFieldV1> fieldsByPath,
        IReadOnlyDictionary<string, object?> inputs,
        string? buyerId)
    {
        var inputPath = field.Path;
        var nested = false;
        if (field.Source == EvaluationInputFieldSource.ExternalInput &&
            field.Path.Contains('.', StringComparison.Ordinal))
        {
            var rootPath = field.Path[..field.Path.IndexOf('.')];
            if (fieldsByPath.TryGetValue(rootPath, out var rootField) &&
                rootField.Source == EvaluationInputFieldSource.ExternalInput)
            {
                inputPath = rootField.Path;
                nested = true;
            }
        }

        var provided = field.Source == EvaluationInputFieldSource.ExternalInput &&
                       IsInputProvided(inputPath, field.Path, inputs, buyerId);
        var needsInput = field.Source == EvaluationInputFieldSource.ExternalInput &&
                         !nested &&
                         !provided &&
                         (field.Required || field.ConditionallyRequired);

        return new RuntimeInputFieldV1
        {
            Path = field.Path,
            InputPath = inputPath,
            Nested = nested,
            Source = field.Source,
            ValueType = field.ValueType,
            DisplayName = field.DisplayName,
            Description = field.Description,
            Unit = field.Unit,
            AllowedValues = field.AllowedValues,
            Precision = field.Precision,
            Required = field.Required,
            ConditionallyRequired = field.ConditionallyRequired,
            Provided = provided,
            NeedsInput = needsInput,
            MissingPolicy = field.MissingPolicy,
            DefaultValue = field.DefaultValue,
            RequirementGroups = field.RequirementGroups,
            UsedBy = field.UsedBy,
            ProducedBy = field.ProducedBy
        };
    }

    private static bool IsInputProvided(
        string inputPath,
        string path,
        IReadOnlyDictionary<string, object?> inputs,
        string? buyerId)
    {
        if (inputs.TryGetValue(inputPath, out var inputValue) && inputValue is not null)
            return true;
        if (inputs.TryGetValue(path, out var exactValue) && exactValue is not null)
            return true;
        if (string.Equals(inputPath, "BuyerCode", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(path, "BuyerCode", StringComparison.OrdinalIgnoreCase))
        {
            return !string.IsNullOrWhiteSpace(buyerId);
        }

        return false;
    }

    private static IReadOnlyList<RuntimeSelectionOptionV1> BuildPackageOptions(
        Buyer? buyer,
        TestItemId testItemId,
        IReadOnlyList<StandardId> standardIds,
        HashSet<StandardFamilyId> familyIds)
    {
        if (buyer is null)
            return Array.Empty<RuntimeSelectionOptionV1>();

        var options = new List<RuntimeSelectionOptionV1>();
        foreach (var package in buyer.Packages
                     .Where(item => item.Status == ScopeStatus.Active)
                     .OrderBy(item => item.PackageId.Value, StringComparer.OrdinalIgnoreCase))
        {
            var matchingLines = package.Lines
                .Where(line => MatchesRequest(line, testItemId, standardIds, familyIds))
                .OrderBy(line => line.LineId.Value, StringComparer.OrdinalIgnoreCase);
            foreach (var line in matchingLines)
            {
                var labelParts = new[] { package.MenuName, package.PackageCode, line.LineId.Value }
                    .Where(part => !string.IsNullOrWhiteSpace(part))
                    .ToArray();
                options.Add(new RuntimeSelectionOptionV1(
                    package.PackageId.Value,
                    line.LineId.Value,
                    labelParts.Length > 0 ? string.Join(" / ", labelParts) : null));
            }
        }

        return options;
    }

    private static bool MatchesRequest(
        PackageItemLine line,
        TestItemId testItemId,
        IReadOnlyList<StandardId> standardIds,
        HashSet<StandardFamilyId> familyIds)
    {
        if (line.TestItemId is not null && line.TestItemId.Equals(testItemId))
            return true;
        if (line.StandardId is not null && standardIds.Any(id => id.Equals(line.StandardId)))
            return true;
        if (line.StandardFamilyId is not null && familyIds.Contains(line.StandardFamilyId))
            return true;
        return false;
    }

    private static bool PackageLineResolvesCapability(
        Buyer? buyer,
        PackageSelectionResolution packages,
        string capability)
    {
        if (buyer is null)
            return false;

        foreach (var decision in packages.Decisions)
        {
            if (string.IsNullOrWhiteSpace(decision.PackageLineId))
                continue;
            try
            {
                var line = buyer.FindPackageLine(
                    BuyerPackageId.Create(decision.PackageId),
                    BuyerPackageLineId.Create(decision.PackageLineId));
                if (line is not null &&
                    line.CapabilityBindings.Any(binding =>
                        string.Equals(binding.Capability, capability, StringComparison.OrdinalIgnoreCase)))
                {
                    return true;
                }
            }
            catch (DomainException)
            {
                // ignore malformed persisted selection; preview diagnostics will describe it
            }
        }

        return false;
    }

    private static IReadOnlyList<EvaluationExchangeCapabilitySelectionInputV1> MergeCapabilitySelections(
        IReadOnlyList<EvaluationExchangeCapabilitySelectionInputV1>? requested,
        IReadOnlyList<EvaluationExchangeCapabilitySelectionInputV1> resolved)
    {
        var result = new List<EvaluationExchangeCapabilitySelectionInputV1>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in (requested ?? Array.Empty<EvaluationExchangeCapabilitySelectionInputV1>())
                     .Where(item => item is not null))
        {
            if (!string.IsNullOrWhiteSpace(item.Capability) &&
                !string.IsNullOrWhiteSpace(item.ProviderReference) &&
                seen.Add($"{item.Capability}|{item.ProviderReference}"))
            {
                result.Add(new EvaluationExchangeCapabilitySelectionInputV1(item.Capability, item.ProviderReference));
            }
        }

        foreach (var item in resolved)
        {
            if (!string.IsNullOrWhiteSpace(item.Capability) &&
                !string.IsNullOrWhiteSpace(item.ProviderReference) &&
                seen.Add($"{item.Capability}|{item.ProviderReference}"))
            {
                result.Add(new EvaluationExchangeCapabilitySelectionInputV1(item.Capability, item.ProviderReference));
            }
        }

        return result;
    }

    private static Dictionary<string, object?> CopyInputs(IReadOnlyDictionary<string, object?>? inputs)
    {
        var copy = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        if (inputs is null)
            return copy;
        foreach (var pair in inputs)
            copy[pair.Key] = pair.Value;
        return copy;
    }

    private static bool IsCapabilityFailure(ApplicationError error)
    {
        if (error.Message.Contains("capability", StringComparison.OrdinalIgnoreCase))
            return true;
        return error.Details.Any(detail =>
            detail.StartsWith("CAPABILITY_PROVIDER_", StringComparison.OrdinalIgnoreCase));
    }

    private static EvaluationDiagnostic ToDiagnostic(ApplicationError error)
        => new(error.Code, error.Message, error.Details.FirstOrDefault());

    private static EvaluationExchangeDiagnosticV1 ToExternalDiagnostic(EvaluationDiagnostic diagnostic)
        => new(diagnostic.Code, diagnostic.Message, diagnostic.Target);

    private static Result<RuntimeInputContractV1> Fail(string code, string message, string? detail = null)
        => Result<RuntimeInputContractV1>.Fail(
            code,
            message,
            string.IsNullOrWhiteSpace(detail) ? Array.Empty<string>() : new[] { detail });

    private sealed class ControlFallbackResult
    {
        public ApplicabilityResolution? Applicability { get; set; }
        public Dictionary<string, object?> ControlOutputs { get; } =
            new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, int> ControlPriorities { get; } =
            new(StringComparer.OrdinalIgnoreCase);
        public List<EvaluationDiagnostic> Diagnostics { get; } = new();
    }
}
