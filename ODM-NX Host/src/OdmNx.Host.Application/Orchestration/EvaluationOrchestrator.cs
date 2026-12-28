using System.Collections;
using System.Globalization;
using OdmNx.Host.Application.Contracts;
using OdmNx.Host.Application.Interfaces;
using OdmNx.Host.Application.Services;
using OdmNx.Host.Domain.Aggregates.ParamDefinitions;
using OdmNx.Host.Domain.Enums;
using OdmNx.Host.Domain.Primitives;
using OdmNx.Host.Domain.ValueObjects;
using OdmNx.ParamEngine.Application.Contracts;
using OdmNx.ParamEngine.Core.Evaluation;
using OdmNx.ParamEngine.Core.Validation;

namespace OdmNx.Host.Application.Orchestration;

/// <summary>
/// 中性求值编排器：套餐选择 → 适用性解析 → 控制策略层执行 → 需求展开与计划拓扑 → 分层调用 Core → 结果与来源汇总。
/// 不依赖 CheckListItem / Order / TestPoint 等外部业务单据；外部关联仅保留不透明 ExternalReference。
/// </summary>
public sealed class EvaluationOrchestrator : IEvaluationOrchestrator
{
    private readonly IPackageSelectionResolver _packageSelectionResolver;
    private readonly IApplicabilityResolver _applicabilityResolver;
    private readonly IEvaluationPlanResolver _planResolver;
    private readonly IParamEngineRuntime _runtime;
    private readonly IEvaluationReplayRuntime? _replayRuntime;
    private readonly IParamDefinitionRepository _paramDefinitions;
    private readonly IClock _clock;

    /// <summary>注入解析器、Core 运行时、可选回放运行时、参数定义仓储与时钟。</summary>
    public EvaluationOrchestrator(
        IPackageSelectionResolver packageSelectionResolver,
        IApplicabilityResolver applicabilityResolver,
        IEvaluationPlanResolver planResolver,
        IParamEngineRuntime runtime,
        IParamDefinitionRepository paramDefinitions,
        IClock clock,
        IEvaluationReplayRuntime? replayRuntime = null)
    {
        _packageSelectionResolver = packageSelectionResolver ?? throw new ArgumentNullException(nameof(packageSelectionResolver));
        _applicabilityResolver = applicabilityResolver ?? throw new ArgumentNullException(nameof(applicabilityResolver));
        _planResolver = planResolver ?? throw new ArgumentNullException(nameof(planResolver));
        _runtime = runtime ?? throw new ArgumentNullException(nameof(runtime));
        _replayRuntime = replayRuntime;
        _paramDefinitions = paramDefinitions ?? throw new ArgumentNullException(nameof(paramDefinitions));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
    }

    /// <summary>执行一次中性求值。</summary>
    public async Task<Result<EvaluationRunResult>> EvaluateAsync(
        EvaluationRequest request,
        CancellationToken cancellationToken = default)
    {
        var normalizedResult = NormalizeRequest(request);
        if (normalizedResult.IsFailure)
            return Result<EvaluationRunResult>.Fail(normalizedResult.Error!);
        request = normalizedResult.Value!;

        var packageResult = await _packageSelectionResolver.ResolveAsync(request, cancellationToken);
        if (packageResult.IsFailure)
            return Result<EvaluationRunResult>.Fail(packageResult.Error!);
        var packages = packageResult.Value!;

        var applicabilityResult = await _applicabilityResolver.ResolveAsync(request, packages, cancellationToken);
        if (applicabilityResult.IsFailure)
            return Result<EvaluationRunResult>.Fail(applicabilityResult.Error!);
        var applicability = applicabilityResult.Value!;

        var diagnostics = new List<EvaluationDiagnostic>();
        diagnostics.AddRange(packages.Diagnostics);
        diagnostics.AddRange(applicability.Diagnostics);

        if (applicability.Outcome == EvaluationOutcome.NotApplicable)
        {
            return Result<EvaluationRunResult>.Ok(
                BuildNotApplicableResult(request, packages, applicability, diagnostics));
        }

        var controlResult = await _planResolver.ResolveControlLayersAsync(
            request,
            packages,
            applicability,
            cancellationToken);
        if (controlResult.IsFailure)
            return Result<EvaluationRunResult>.Fail(controlResult.Error!);
        var controlLayers = controlResult.Value!;

        var generated = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        var parameterResolutions = new List<ParameterResolution>();
        var layerExecutions = new List<LayerExecutionTrace>();
        var selectedCandidates = new Dictionary<string, SelectedParameterCandidate>(StringComparer.OrdinalIgnoreCase);
        var sealedParameters = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var requirementSealedParameters = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var hiddenFromConditions = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var requirementHiddenParameters = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var sourcePrecedences = new Dictionary<string, IReadOnlyList<ParameterSourceKind>>(StringComparer.OrdinalIgnoreCase);
        var sourceConflicts = new List<ParameterSourceConflict>();

        try
        {
            foreach (var controlLayer in controlLayers.Layers)
            {
                cancellationToken.ThrowIfCancellationRequested();
                await ExecuteLayerAsync(
                    request,
                    packages,
                    controlLayer,
                    generated,
                    selectedCandidates,
                    sealedParameters,
                    requirementSealedParameters,
                    hiddenFromConditions,
                    requirementHiddenParameters,
                    sourcePrecedences,
                    sourceConflicts,
                    parameterResolutions,
                    layerExecutions,
                    _runtime.EvaluateAsync,
                    cancellationToken);
            }

            var planResult = await _planResolver.ResolveAsync(
                request,
                packages,
                applicability,
                new Dictionary<string, object?>(generated, StringComparer.OrdinalIgnoreCase),
                controlLayers.Layers,
                cancellationToken);
            if (planResult.IsFailure)
                return Result<EvaluationRunResult>.Fail(planResult.Error!);
            var plan = planResult.Value!;
            diagnostics.AddRange(plan.Diagnostics);

            foreach (var requirement in plan.Requirements)
            {
                if (requirement.IsSealed)
                    requirementSealedParameters.Add(requirement.ParamName);
                if (!requirement.IsEligibleAsCondition)
                {
                    requirementHiddenParameters.Add(requirement.ParamName);
                    hiddenFromConditions.Add(requirement.ParamName);
                }

                if (requirement.SourcePrecedence is { Count: > 0 } precedence &&
                    !sourcePrecedences.ContainsKey(requirement.ParamName))
                {
                    sourcePrecedences[requirement.ParamName] = precedence;
                }
            }

            foreach (var layer in plan.Layers.Where(layer => !layer.IsControlLayer))
            {
                cancellationToken.ThrowIfCancellationRequested();
                await ExecuteLayerAsync(
                    request,
                    packages,
                    layer,
                    generated,
                    selectedCandidates,
                    sealedParameters,
                    requirementSealedParameters,
                    hiddenFromConditions,
                    requirementHiddenParameters,
                    sourcePrecedences,
                    sourceConflicts,
                    parameterResolutions,
                    layerExecutions,
                    _runtime.EvaluateAsync,
                    cancellationToken);
            }

            ApplyNotApplicableParameters(applicability, plan, generated, parameterResolutions);
            var validation = ValidateRequirements(
                plan,
                request,
                generated,
                parameterResolutions,
                layerExecutions);
            validation = await ValidateParametersAsync(
                validation,
                generated,
                parameterResolutions,
                cancellationToken);
            if (sourceConflicts.Count > 0)
            {
                validation = validation with
                {
                    Status = validation.Status == ValidationStatus.Invalid
                        ? ValidationStatus.Invalid
                        : ValidationStatus.NeedsManualReview,
                    RequiresManualReview = true,
                    SourceConflicts = sourceConflicts.ToArray()
                };
            }

            var finalOutcome = applicability.Outcome switch
            {
                EvaluationOutcome.ForcedCompleted => EvaluationOutcome.ForcedCompleted,
                EvaluationOutcome.PartiallyNotApplicable => EvaluationOutcome.PartiallyNotApplicable,
                _ => EvaluationOutcome.Completed
            };

            return Result<EvaluationRunResult>.Ok(
                new EvaluationRunResult(
                    Guid.NewGuid(),
                    finalOutcome,
                    request.TestItemId,
                    request.StandardIds,
                    request.BuyerId,
                    packages.Decisions,
                    applicability.Decisions,
                    plan,
                    validation,
                    new Dictionary<string, object?>(generated, StringComparer.OrdinalIgnoreCase),
                    parameterResolutions,
                    layerExecutions,
                    diagnostics,
                    request.ExternalReference,
                    _clock.UtcNow));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (RuleSetNotFoundException ex)
        {
            return Result<EvaluationRunResult>.Fail(
                HostErrorCodes.ConfigurationConflict,
                ex.Message,
                new[] { ex.RequestedVersion ?? "<active>" });
        }
        catch (RuleSetValidationException ex)
        {
            return Result<EvaluationRunResult>.Fail(
                HostErrorCodes.DomainRuleViolation,
                ex.Message,
                ex.Result.Issues
                    .Select(issue => $"[{issue.Code}] {(string.IsNullOrWhiteSpace(issue.RuleId) ? string.Empty : $"({issue.RuleId}) ")}{issue.Message}")
                    .ToArray());
        }
        catch (Exception ex)
        {
            return Result<EvaluationRunResult>.Fail(
                HostErrorCodes.InternalError,
                $"Evaluation execution failed: {ex.Message}",
                new[] { ex.GetType().Name });
        }
    }

    /// <summary>
    /// 模拟编排（plan-only）：解析套餐/适用性/控制层与完整求值计划，不执行普通规则层、不落库。
    /// 为得到需求组激活所需的控制输出，控制层规则仍会执行；普通层仅进入计划不执行。
    /// </summary>
    public async Task<Result<EvaluationPlanPreview>> PreviewPlanAsync(
        EvaluationRequest request,
        CancellationToken cancellationToken = default)
    {
        var normalizedResult = NormalizeRequest(request);
        if (normalizedResult.IsFailure)
            return Result<EvaluationPlanPreview>.Fail(normalizedResult.Error!);
        request = normalizedResult.Value!;

        var packageResult = await _packageSelectionResolver.ResolveAsync(request, cancellationToken);
        if (packageResult.IsFailure)
            return Result<EvaluationPlanPreview>.Fail(packageResult.Error!);
        var packages = packageResult.Value!;

        var applicabilityResult = await _applicabilityResolver.ResolveAsync(request, packages, cancellationToken);
        if (applicabilityResult.IsFailure)
            return Result<EvaluationPlanPreview>.Fail(applicabilityResult.Error!);
        var applicability = applicabilityResult.Value!;

        var diagnostics = new List<EvaluationDiagnostic>();
        diagnostics.AddRange(packages.Diagnostics);
        diagnostics.AddRange(applicability.Diagnostics);

        if (applicability.Outcome == EvaluationOutcome.NotApplicable)
        {
            var emptyPlan = new EvaluationPlanSnapshot(
                Array.Empty<EvaluationPlanLayer>(),
                Array.Empty<EffectiveRequirement>(),
                diagnostics);
            return Result<EvaluationPlanPreview>.Ok(new EvaluationPlanPreview
            {
                Outcome = EvaluationOutcome.NotApplicable,
                PackageSelections = packages.Decisions,
                ApplicabilityDecisions = applicability.Decisions,
                Plan = emptyPlan,
                ControlOutputs = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase),
                Diagnostics = diagnostics,
                PreviewedAtUtc = DateTime.SpecifyKind(_clock.UtcNow, DateTimeKind.Utc)
            });
        }

        var controlResult = await _planResolver.ResolveControlLayersAsync(
            request,
            packages,
            applicability,
            cancellationToken);
        if (controlResult.IsFailure)
            return Result<EvaluationPlanPreview>.Fail(controlResult.Error!);
        var controlLayers = controlResult.Value!;

        var controlOutputs = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        var selectedCandidates = new Dictionary<string, SelectedParameterCandidate>(StringComparer.OrdinalIgnoreCase);
        var sealedParameters = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var requirementSealedParameters = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var hiddenFromConditions = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var requirementHiddenParameters = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var sourcePrecedences = new Dictionary<string, IReadOnlyList<ParameterSourceKind>>(StringComparer.OrdinalIgnoreCase);
        var sourceConflicts = new List<ParameterSourceConflict>();
        var parameterResolutions = new List<ParameterResolution>();
        var layerExecutions = new List<LayerExecutionTrace>();

        try
        {
            foreach (var controlLayer in controlLayers.Layers)
            {
                cancellationToken.ThrowIfCancellationRequested();
                await ExecuteLayerAsync(
                    request,
                    packages,
                    controlLayer,
                    controlOutputs,
                    selectedCandidates,
                    sealedParameters,
                    requirementSealedParameters,
                    hiddenFromConditions,
                    requirementHiddenParameters,
                    sourcePrecedences,
                    sourceConflicts,
                    parameterResolutions,
                    layerExecutions,
                    _runtime.EvaluateAsync,
                    cancellationToken);
            }

            var planResult = await _planResolver.ResolveAsync(
                request,
                packages,
                applicability,
                new Dictionary<string, object?>(controlOutputs, StringComparer.OrdinalIgnoreCase),
                controlLayers.Layers,
                cancellationToken);
            if (planResult.IsFailure)
                return Result<EvaluationPlanPreview>.Fail(planResult.Error!);

            var plan = planResult.Value!;
            diagnostics.AddRange(plan.Diagnostics);
            var outcome = applicability.Outcome switch
            {
                EvaluationOutcome.ForcedCompleted => EvaluationOutcome.ForcedCompleted,
                EvaluationOutcome.PartiallyNotApplicable => EvaluationOutcome.PartiallyNotApplicable,
                _ => EvaluationOutcome.Completed
            };

            return Result<EvaluationPlanPreview>.Ok(new EvaluationPlanPreview
            {
                Outcome = outcome,
                PackageSelections = packages.Decisions,
                ApplicabilityDecisions = applicability.Decisions,
                Plan = plan,
                ControlOutputs = new Dictionary<string, object?>(controlOutputs, StringComparer.OrdinalIgnoreCase),
                Diagnostics = diagnostics,
                PreviewedAtUtc = DateTime.SpecifyKind(_clock.UtcNow, DateTimeKind.Utc)
            });
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (RuleSetNotFoundException ex)
        {
            return Result<EvaluationPlanPreview>.Fail(
                HostErrorCodes.ConfigurationConflict,
                ex.Message,
                new[] { ex.RequestedVersion ?? "<active>" });
        }
        catch (RuleSetValidationException ex)
        {
            return Result<EvaluationPlanPreview>.Fail(
                HostErrorCodes.DomainRuleViolation,
                ex.Message,
                ex.Result.Issues
                    .Select(issue => $"[{issue.Code}] {(string.IsNullOrWhiteSpace(issue.RuleId) ? string.Empty : $"({issue.RuleId}) ")}{issue.Message}")
                    .ToArray());
        }
        catch (Exception ex)
        {
            return Result<EvaluationPlanPreview>.Fail(
                HostErrorCodes.InternalError,
                $"Evaluation plan preview failed: {ex.Message}",
                new[] { ex.GetType().Name });
        }
    }

    /// <summary>
    /// 按保存的计划快照确定性回放：不重新解析套餐/适用性/需求/提供者，
    /// 直接按保存的计划层顺序执行并重新生成校验结果。
    /// </summary>
    public async Task<Result<EvaluationRunResult>> ReplayAsync(
        EvaluationRequest request,
        EvaluationRunResult storedResult,
        CancellationToken cancellationToken = default)
    {
        if (storedResult is null)
            return Result<EvaluationRunResult>.Fail(
                HostErrorCodes.InvalidRequest,
                "Stored evaluation result is required for replay.");

        if (_replayRuntime is null)
            return Result<EvaluationRunResult>.Fail(
                HostErrorCodes.InternalError,
                "Replay runtime is not configured.");

        var normalizedResult = NormalizeRequest(request);
        if (normalizedResult.IsFailure)
            return Result<EvaluationRunResult>.Fail(normalizedResult.Error!);
        request = normalizedResult.Value!;

        if (storedResult.Plan is null)
        {
            return Result<EvaluationRunResult>.Ok(new EvaluationRunResult(
                Guid.NewGuid(),
                storedResult.Outcome,
                request.TestItemId,
                request.StandardIds,
                request.BuyerId,
                storedResult.PackageSelections,
                storedResult.ApplicabilityDecisions,
                null,
                storedResult.Validation,
                storedResult.Parameters,
                storedResult.ParameterResolutions,
                storedResult.LayerExecutions,
                storedResult.Diagnostics,
                storedResult.ExternalReference,
                _clock.UtcNow));
        }

        var plan = storedResult.Plan;
        var packages = new PackageSelectionResolution(
            storedResult.PackageSelections,
            Array.Empty<EvaluationDiagnostic>());
        var applicability = new ApplicabilityResolution(
            storedResult.ApplicabilityDecisions,
            storedResult.Outcome,
            Array.Empty<EvaluationDiagnostic>());

        var generated = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        var parameterResolutions = new List<ParameterResolution>();
        var layerExecutions = new List<LayerExecutionTrace>();
        var selectedCandidates = new Dictionary<string, SelectedParameterCandidate>(StringComparer.OrdinalIgnoreCase);
        var sealedParameters = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var requirementSealedParameters = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var hiddenFromConditions = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var requirementHiddenParameters = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var sourcePrecedences = new Dictionary<string, IReadOnlyList<ParameterSourceKind>>(StringComparer.OrdinalIgnoreCase);
        var sourceConflicts = new List<ParameterSourceConflict>();
        var diagnostics = new List<EvaluationDiagnostic>();

        try
        {
            foreach (var requirement in plan.Requirements)
            {
                if (requirement.IsSealed)
                    requirementSealedParameters.Add(requirement.ParamName);
                if (!requirement.IsEligibleAsCondition)
                {
                    requirementHiddenParameters.Add(requirement.ParamName);
                    hiddenFromConditions.Add(requirement.ParamName);
                }

                if (requirement.SourcePrecedence is { Count: > 0 } precedence &&
                    !sourcePrecedences.ContainsKey(requirement.ParamName))
                {
                    sourcePrecedences[requirement.ParamName] = precedence;
                }
            }

            foreach (var layer in plan.Layers.OrderBy(layer => layer.Order))
            {
                cancellationToken.ThrowIfCancellationRequested();
                await ExecuteLayerAsync(
                    request,
                    packages,
                    layer,
                    generated,
                    selectedCandidates,
                    sealedParameters,
                    requirementSealedParameters,
                    hiddenFromConditions,
                    requirementHiddenParameters,
                    sourcePrecedences,
                    sourceConflicts,
                    parameterResolutions,
                    layerExecutions,
                    _replayRuntime.EvaluateAsync,
                    cancellationToken);
            }

            ApplyNotApplicableParameters(applicability, plan, generated, parameterResolutions);
            var validation = ValidateRequirements(
                plan,
                request,
                generated,
                parameterResolutions,
                layerExecutions);
            validation = await ValidateParametersAsync(
                validation,
                generated,
                parameterResolutions,
                cancellationToken);
            if (sourceConflicts.Count > 0)
            {
                validation = validation with
                {
                    Status = validation.Status == ValidationStatus.Invalid
                        ? ValidationStatus.Invalid
                        : ValidationStatus.NeedsManualReview,
                    RequiresManualReview = true,
                    SourceConflicts = sourceConflicts.ToArray()
                };
            }

            var finalOutcome = applicability.Outcome switch
            {
                EvaluationOutcome.ForcedCompleted => EvaluationOutcome.ForcedCompleted,
                EvaluationOutcome.PartiallyNotApplicable => EvaluationOutcome.PartiallyNotApplicable,
                _ => EvaluationOutcome.Completed
            };
            if (storedResult.Outcome == EvaluationOutcome.NotApplicable)
                finalOutcome = EvaluationOutcome.NotApplicable;

            return Result<EvaluationRunResult>.Ok(new EvaluationRunResult(
                Guid.NewGuid(),
                finalOutcome,
                request.TestItemId,
                request.StandardIds,
                request.BuyerId,
                packages.Decisions,
                applicability.Decisions,
                plan,
                validation,
                generated,
                parameterResolutions,
                layerExecutions,
                diagnostics,
                request.ExternalReference ?? storedResult.ExternalReference,
                _clock.UtcNow));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (RuleSetNotFoundException ex)
        {
            return Result<EvaluationRunResult>.Fail(
                HostErrorCodes.ConfigurationConflict,
                ex.Message,
                new[] { ex.RequestedVersion ?? "<active>" });
        }
        catch (RuleSetValidationException ex)
        {
            return Result<EvaluationRunResult>.Fail(
                HostErrorCodes.DomainRuleViolation,
                ex.Message,
                ex.Result.Issues
                    .Select(issue => $"[{issue.Code}] {(string.IsNullOrWhiteSpace(issue.RuleId) ? string.Empty : $"({issue.RuleId}) ")}{issue.Message}")
                    .ToArray());
        }
        catch (Exception ex)
        {
            return Result<EvaluationRunResult>.Fail(
                HostErrorCodes.InternalError,
                $"Evaluation replay failed: {ex.Message}",
                new[] { ex.GetType().Name });
        }
    }

    private async Task ExecuteLayerAsync(
        EvaluationRequest request,
        PackageSelectionResolution packages,
        EvaluationPlanLayer layer,
        Dictionary<string, object?> generated,
        Dictionary<string, SelectedParameterCandidate> selectedCandidates,
        HashSet<string> sealedParameters,
        HashSet<string> requirementSealedParameters,
        HashSet<string> hiddenFromConditions,
        HashSet<string> requirementHiddenParameters,
        IReadOnlyDictionary<string, IReadOnlyList<ParameterSourceKind>> sourcePrecedences,
        List<ParameterSourceConflict> sourceConflicts,
        List<ParameterResolution> resolutions,
        List<LayerExecutionTrace> executions,
        Func<ParamEvaluationRequest, CancellationToken, Task<ParamEvaluationResult>> evaluateRuntime,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(layer.RuleSetReference))
            return;

        var conditions = RuntimeConditionContextBuilder.Build(
            request,
            packages,
            generated,
            sealedParameters,
            hiddenFromConditions);
        var coreRequest = new ParamEvaluationRequest
        {
            TestItemId = request.TestItemId,
            StandardIds = request.StandardIds,
            BuyerCode = request.BuyerId,
            Conditions = conditions,
            RuleSetVersion = layer.RuleSetReference,
            TraceLevel = request.TraceLevel
        };

        var result = await evaluateRuntime(coreRequest, cancellationToken);

        foreach (var pair in result.Parameters)
        {
            ApplyParameterCandidate(
                pair.Key,
                pair.Value,
                layer,
                request,
                generated,
                selectedCandidates,
                sealedParameters,
                requirementSealedParameters,
                hiddenFromConditions,
                requirementHiddenParameters,
                sourcePrecedences,
                sourceConflicts,
                resolutions);
        }

        executions.Add(new LayerExecutionTrace(
            layer.LayerKey,
            layer.ScopeType,
            layer.ScopeKey,
            layer.RuleSetReference,
            result.Parameters.Keys.OrderBy(key => key, StringComparer.OrdinalIgnoreCase).ToArray(),
            result.RuleTraces));
    }

    private static void ApplyParameterCandidate(
        string paramName,
        object? value,
        EvaluationPlanLayer layer,
        EvaluationRequest request,
        Dictionary<string, object?> generated,
        Dictionary<string, SelectedParameterCandidate> selectedCandidates,
        HashSet<string> sealedParameters,
        HashSet<string> requirementSealedParameters,
        HashSet<string> hiddenFromConditions,
        HashSet<string> requirementHiddenParameters,
        IReadOnlyDictionary<string, IReadOnlyList<ParameterSourceKind>> sourcePrecedences,
        List<ParameterSourceConflict> sourceConflicts,
        List<ParameterResolution> resolutions)
    {
        var isSealed = requirementSealedParameters.Contains(paramName) ||
                       layer.SealedParameters.Any(sealedParam =>
                           string.Equals(sealedParam, paramName, StringComparison.OrdinalIgnoreCase));
        var isEligibleAsCondition = !requirementHiddenParameters.Contains(paramName) &&
                                    !layer.HiddenConditionParameters.Any(hidden =>
                                        string.Equals(hidden, paramName, StringComparison.OrdinalIgnoreCase));
        var sourcePriority = ResolveCandidatePriority(paramName, layer, sourcePrecedences);
        var candidate = new SelectedParameterCandidate(
            value,
            layer.LayerKey,
            layer.RuleSetReference,
            isSealed,
            sourcePriority,
            isEligibleAsCondition);

        if (!selectedCandidates.TryGetValue(paramName, out var existing))
        {
            SelectCandidate(
                paramName,
                candidate,
                layer,
                request,
                generated,
                selectedCandidates,
                sealedParameters,
                hiddenFromConditions,
                sourceConflicts,
                resolutions);
            return;
        }

        if (existing.IsSealed && candidate.IsSealed)
        {
            if (ValuesEquivalent(existing.Value, candidate.Value))
            {
                AddRejectedResolution(paramName, candidate, layer, "DUPLICATE_SEALED_VALUE", resolutions);
                return;
            }

            if (candidate.SourcePriority > existing.SourcePriority)
            {
                SelectCandidate(
                    paramName,
                    candidate,
                    layer,
                    request,
                    generated,
                    selectedCandidates,
                    sealedParameters,
                    hiddenFromConditions,
                    sourceConflicts,
                    resolutions);
                return;
            }

            if (candidate.SourcePriority < existing.SourcePriority)
            {
                AddRejectedResolution(paramName, candidate, layer, "SEALED_LOWER_PRIORITY", resolutions);
                return;
            }

            AddSourceConflict(
                paramName,
                existing,
                candidate,
                HostParameterSourceConflictCodes.SealedSamePriorityConflict,
                $"Multiple sealed sources at the same priority produced different values for '{paramName}'.",
                sourceConflicts);
            SelectCandidate(
                paramName,
                candidate,
                layer,
                request,
                generated,
                selectedCandidates,
                sealedParameters,
                hiddenFromConditions,
                sourceConflicts,
                resolutions);
            return;
        }

        if (existing.IsSealed)
        {
            AddRejectedResolution(paramName, candidate, layer, "SEALED_PROTECTED", resolutions);
            return;
        }

        if (candidate.IsSealed)
        {
            SelectCandidate(
                paramName,
                candidate,
                layer,
                request,
                generated,
                selectedCandidates,
                sealedParameters,
                hiddenFromConditions,
                sourceConflicts,
                resolutions);
            return;
        }

        if (candidate.SourcePriority > existing.SourcePriority)
        {
            SelectCandidate(
                paramName,
                candidate,
                layer,
                request,
                generated,
                selectedCandidates,
                sealedParameters,
                hiddenFromConditions,
                sourceConflicts,
                resolutions);
            return;
        }

        if (candidate.SourcePriority < existing.SourcePriority)
        {
            AddRejectedResolution(paramName, candidate, layer, "LOWER_SOURCE_PRIORITY", resolutions);
            return;
        }

        if (ValuesEquivalent(existing.Value, candidate.Value))
        {
            AddRejectedResolution(paramName, candidate, layer, "DUPLICATE_VALUE", resolutions);
            return;
        }

        AddSourceConflict(
            paramName,
            existing,
            candidate,
            HostParameterSourceConflictCodes.SamePriorityConflict,
            $"Multiple sources at the same priority produced different values for '{paramName}'.",
            sourceConflicts);
        SelectCandidate(
            paramName,
            candidate,
            layer,
            request,
            generated,
            selectedCandidates,
            sealedParameters,
            hiddenFromConditions,
            sourceConflicts,
            resolutions);
    }

    private static int ResolveCandidatePriority(
        string paramName,
        EvaluationPlanLayer layer,
        IReadOnlyDictionary<string, IReadOnlyList<ParameterSourceKind>> sourcePrecedences)
    {
        if (sourcePrecedences.TryGetValue(paramName, out var precedence) && precedence.Count > 0)
        {
            for (var index = 0; index < precedence.Count; index++)
            {
                if (precedence[index] == layer.SourceKind)
                    return (precedence.Count - index) * 100;
            }

            return 0;
        }

        return layer.SourcePriority;
    }

    private static void SelectCandidate(
        string paramName,
        SelectedParameterCandidate candidate,
        EvaluationPlanLayer layer,
        EvaluationRequest request,
        Dictionary<string, object?> generated,
        Dictionary<string, SelectedParameterCandidate> selectedCandidates,
        HashSet<string> sealedParameters,
        HashSet<string> hiddenFromConditions,
        List<ParameterSourceConflict> sourceConflicts,
        List<ParameterResolution> resolutions)
    {
        generated[paramName] = candidate.Value;
        selectedCandidates[paramName] = candidate;
        if (candidate.IsSealed)
            sealedParameters.Add(paramName);
        else
            sealedParameters.Remove(paramName);
        if (candidate.IsEligibleAsCondition)
            hiddenFromConditions.Remove(paramName);
        else
            hiddenFromConditions.Add(paramName);

        resolutions.Add(new ParameterResolution(
            paramName,
            candidate.Value,
            layer.LayerKey,
            layer.ScopeType,
            layer.ScopeKey,
            layer.RuleSetReference,
            candidate.IsSealed,
            true,
            null,
            candidate.SourcePriority,
            candidate.IsEligibleAsCondition));

        sourceConflicts.RemoveAll(conflict =>
            string.Equals(conflict.ParamName, paramName, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(conflict.ReasonCode, HostParameterSourceConflictCodes.SealedInputConflict, StringComparison.Ordinal));

        if (candidate.IsSealed &&
            request.Inputs.TryGetValue(paramName, out var inputValue) &&
            inputValue is not null &&
            !ValuesEquivalent(inputValue, candidate.Value))
        {
            sourceConflicts.Add(new ParameterSourceConflict(
                paramName,
                layer.LayerKey,
                candidate.Value,
                "RequestInput",
                null,
                inputValue,
                HostParameterSourceConflictCodes.SealedInputConflict,
                $"Sealed source '{layer.LayerKey}' produced '{candidate.Value}', but request input provided different value '{inputValue}'."));
        }
    }

    private static void AddRejectedResolution(
        string paramName,
        SelectedParameterCandidate candidate,
        EvaluationPlanLayer layer,
        string rejectionReason,
        List<ParameterResolution> resolutions)
    {
        resolutions.Add(new ParameterResolution(
            paramName,
            candidate.Value,
            layer.LayerKey,
            layer.ScopeType,
            layer.ScopeKey,
            layer.RuleSetReference,
            candidate.IsSealed,
            false,
            rejectionReason,
            candidate.SourcePriority,
            candidate.IsEligibleAsCondition));
    }

    private static void AddSourceConflict(
        string paramName,
        SelectedParameterCandidate selected,
        SelectedParameterCandidate conflicting,
        string reasonCode,
        string message,
        List<ParameterSourceConflict> sourceConflicts)
    {
        sourceConflicts.Add(new ParameterSourceConflict(
            paramName,
            selected.LayerKey,
            selected.Value,
            conflicting.LayerKey,
            conflicting.RuleSetReference,
            conflicting.Value,
            reasonCode,
            message));
    }

    private static bool ValuesEquivalent(object? left, object? right)
    {
        if (ReferenceEquals(left, right))
            return true;
        if (left is null || right is null)
            return false;
        if (left is string leftString && right is string rightString)
            return string.Equals(leftString, rightString, StringComparison.Ordinal);

        if (TryToDecimal(left, out var leftDecimal) && TryToDecimal(right, out var rightDecimal))
            return leftDecimal == rightDecimal;

        return Equals(left, right);
    }

    private sealed record SelectedParameterCandidate(
        object? Value,
        string LayerKey,
        string RuleSetReference,
        bool IsSealed,
        int SourcePriority,
        bool IsEligibleAsCondition);

    private static void ApplyNotApplicableParameters(
        ApplicabilityResolution applicability,
        EvaluationPlanSnapshot? plan,
        Dictionary<string, object?> generated,
        List<ParameterResolution> resolutions)
    {
        var paramNames = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var decision in applicability.Decisions
                     .Where(decision =>
                         decision.TargetType == ApplicabilityTargetType.Parameter &&
                         decision.Outcome == ApplicabilityDecisionOutcome.NotApplicable &&
                         !string.IsNullOrWhiteSpace(decision.TargetKey)))
        {
            paramNames.Add(decision.TargetKey!);
        }

        if (plan is not null)
        {
            foreach (var requirement in plan.Requirements.Where(item => item.IsNotApplicable))
                paramNames.Add(requirement.ParamName);
        }

        foreach (var paramName in paramNames)
        {
            generated[paramName] = "N/A";
            resolutions.Add(new ParameterResolution(
                paramName,
                "N/A",
                "ApplicabilityPolicy",
                null,
                null,
                null));
        }
    }

    private EvaluationRunResult BuildNotApplicableResult(
        EvaluationRequest request,
        PackageSelectionResolution packages,
        ApplicabilityResolution applicability,
        List<EvaluationDiagnostic> diagnostics)
    {
        var parameters = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        var resolutions = new List<ParameterResolution>();
        ApplyNotApplicableParameters(applicability, null, parameters, resolutions);

        return new EvaluationRunResult(
            Guid.NewGuid(),
            EvaluationOutcome.NotApplicable,
            request.TestItemId,
            request.StandardIds,
            request.BuyerId,
            packages.Decisions,
            applicability.Decisions,
            null,
            EvaluationValidationResult.EmptyValid,
            parameters,
            resolutions,
            Array.Empty<LayerExecutionTrace>(),
            diagnostics,
            request.ExternalReference,
            _clock.UtcNow);
    }

    private const string RequirementDefaultSourceKey = "RequirementDefault";

    private static EvaluationValidationResult ValidateRequirements(
        EvaluationPlanSnapshot plan,
        EvaluationRequest request,
        Dictionary<string, object?> generated,
        List<ParameterResolution> resolutions,
        IReadOnlyList<LayerExecutionTrace> layerExecutions)
    {
        if (plan.Requirements.Count == 0)
            return EvaluationValidationResult.EmptyValid;

        var items = new List<RequirementValidationItem>();
        var supplementLayers = plan.Layers
            .Where(layer => layer.ScopeType == RuleSetScopeType.TestItemStandardBinding)
            .ToList();

        foreach (var requirement in plan.Requirements)
        {
            if (requirement.IsNotApplicable)
            {
                items.Add(CreateValidationItem(
                    requirement,
                    RequirementValidationStatus.NotApplicable,
                    RequirementMissingReason.NotApplicable,
                    RequirementValueSource.NotApplicable,
                    "N/A",
                    "ApplicabilityPolicy",
                    null,
                    false,
                    null));
                continue;
            }

            var resolutionsForParam = resolutions
                .Where(resolution => string.Equals(
                    resolution.ParamName,
                    requirement.ParamName,
                    StringComparison.OrdinalIgnoreCase))
                .ToList();
            var lastResolution = resolutionsForParam.LastOrDefault(resolution => resolution.IsSelected);
            var hasGenerated = generated.TryGetValue(requirement.ParamName, out var generatedValue) &&
                               generatedValue is not null;

            if (requirement.MissingPolicy == RequirementMissingPolicy.UseSupplementRule)
            {
                items.Add(ValidateSupplementRequirement(
                    requirement,
                    generatedValue,
                    resolutionsForParam,
                    supplementLayers,
                    layerExecutions));
                continue;
            }

            if (hasGenerated)
            {
                if (string.Equals(
                        lastResolution?.SourceLayerKey,
                        RequirementDefaultSourceKey,
                        StringComparison.Ordinal))
                {
                    items.Add(CreateValidationItem(
                        requirement,
                        RequirementValidationStatus.FilledByDefault,
                        RequirementMissingReason.DefaultApplied,
                        RequirementValueSource.Default,
                        generatedValue,
                        RequirementDefaultSourceKey,
                        null,
                        false,
                        null));
                }
                else
                {
                    items.Add(CreateValidationItem(
                        requirement,
                        RequirementValidationStatus.SatisfiedByRule,
                        RequirementMissingReason.None,
                        RequirementValueSource.Rule,
                        generatedValue,
                        lastResolution?.SourceLayerKey,
                        lastResolution?.RuleSetReference,
                        false,
                        null));
                }

                continue;
            }

            if (request.Inputs.TryGetValue(requirement.ParamName, out var inputValue) && inputValue is not null)
            {
                items.Add(CreateValidationItem(
                    requirement,
                    RequirementValidationStatus.SatisfiedByInput,
                    RequirementMissingReason.None,
                    RequirementValueSource.Input,
                    inputValue,
                    null,
                    null,
                    false,
                    null));
                continue;
            }

            var failureReason = ClassifyMissingReason(requirement.ParamName, layerExecutions);
            switch (requirement.MissingPolicy)
            {
                case RequirementMissingPolicy.UseDefault:
                {
                    var defaultReason = failureReason is RequirementMissingReason.RuleExecutionFailed
                        or RequirementMissingReason.ConditionUnknown
                        or RequirementMissingReason.RequiredAssignmentSkipped
                        ? failureReason
                        : RequirementMissingReason.DefaultApplied;
                    var isFallback = defaultReason != RequirementMissingReason.DefaultApplied;
                    generated[requirement.ParamName] = requirement.DefaultValue;
                    resolutions.Add(new ParameterResolution(
                        requirement.ParamName,
                        requirement.DefaultValue,
                        RequirementDefaultSourceKey,
                        null,
                        null,
                        null,
                        false,
                        true,
                        null,
                        HostParameterSourcePriorities.RequirementDefault,
                        requirement.IsEligibleAsCondition));
                    items.Add(CreateValidationItem(
                        requirement,
                        isFallback
                            ? RequirementValidationStatus.FallbackDefaultApplied
                            : RequirementValidationStatus.FilledByDefault,
                        defaultReason,
                        RequirementValueSource.Default,
                        requirement.DefaultValue,
                        RequirementDefaultSourceKey,
                        null,
                        isFallback,
                        isFallback
                            ? $"Default value was applied as a fallback after missing cause '{failureReason}'."
                            : null));
                    break;
                }

                case RequirementMissingPolicy.RequireInput:
                {
                    var reason = failureReason == RequirementMissingReason.NoRuleProduced
                        ? RequirementMissingReason.InputNotProvided
                        : failureReason;
                    if (requirement.IsRequired)
                    {
                        items.Add(CreateValidationItem(
                            requirement,
                            RequirementValidationStatus.MissingRequired,
                            reason,
                            RequirementValueSource.None,
                            null,
                            null,
                            null,
                            true,
                            "Required input/parameter is missing."));
                    }
                    else
                    {
                        items.Add(CreateValidationItem(
                            requirement,
                            RequirementValidationStatus.OptionalNotProduced,
                            reason,
                            RequirementValueSource.None,
                            null,
                            null,
                            null,
                            false,
                            null));
                    }

                    break;
                }

                case RequirementMissingPolicy.FailValidation:
                {
                    if (requirement.IsRequired)
                    {
                        items.Add(CreateValidationItem(
                            requirement,
                            RequirementValidationStatus.FailedValidation,
                            failureReason,
                            RequirementValueSource.None,
                            null,
                            null,
                            null,
                            true,
                            "Requirement failed validation because the parameter is missing."));
                    }
                    else
                    {
                        items.Add(CreateValidationItem(
                            requirement,
                            RequirementValidationStatus.OptionalNotProduced,
                            failureReason,
                            RequirementValueSource.None,
                            null,
                            null,
                            null,
                            false,
                            null));
                    }

                    break;
                }

                default:
                {
                    items.Add(CreateValidationItem(
                        requirement,
                        requirement.IsRequired
                            ? RequirementValidationStatus.MissingRequired
                            : RequirementValidationStatus.OptionalNotProduced,
                        failureReason,
                        RequirementValueSource.None,
                        null,
                        null,
                        null,
                        requirement.IsRequired,
                        "Unsupported requirement missing policy."));
                    break;
                }
            }
        }

        var requiresManualReview = items.Any(item => item.RequiresManualReview);
        return new EvaluationValidationResult(
            requiresManualReview ? ValidationStatus.NeedsManualReview : ValidationStatus.Valid,
            requiresManualReview,
            items,
            Array.Empty<ParameterValidationItem>());
    }

    private async Task<EvaluationValidationResult> ValidateParametersAsync(
        EvaluationValidationResult requirementValidation,
        Dictionary<string, object?> generated,
        IReadOnlyList<ParameterResolution> resolutions,
        CancellationToken cancellationToken)
    {
        var parameterValidations = new List<ParameterValidationItem>();

        foreach (var pair in generated.OrderBy(item => item.Key, StringComparer.OrdinalIgnoreCase))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var paramName = pair.Key;
            var value = pair.Value;

            // 能力提供者选择保留控制键不是业务结果参数，不纳入 P8-02 参数定义校验。
            if (paramName.StartsWith(HostCapabilityControlOutputs.ProviderPrefix, StringComparison.OrdinalIgnoreCase))
                continue;
            var lastResolution = resolutions.LastOrDefault(resolution =>
                resolution.IsSelected &&
                string.Equals(resolution.ParamName, paramName, StringComparison.OrdinalIgnoreCase));

            if (string.Equals(lastResolution?.SourceLayerKey, "ApplicabilityPolicy", StringComparison.Ordinal) &&
                Equals(value, "N/A"))
            {
                continue;
            }

            var definition = await _paramDefinitions.GetByNameAsync(paramName, cancellationToken);
            var actualType = value?.GetType().Name ?? "null";

            if (definition is null)
            {
                parameterValidations.Add(new ParameterValidationItem(
                    paramName,
                    ParameterValidationStatus.DefinitionNotFound,
                    value,
                    null,
                    actualType,
                    null,
                    null,
                    lastResolution?.SourceLayerKey,
                    lastResolution?.RuleSetReference,
                    true,
                    HostParameterValidationReasonCodes.DefinitionNotFound,
                    $"Parameter definition '{paramName}' was not found."));
                continue;
            }

            var expectedAllowedValues = definition.AllowedValues.Count > 0
                ? definition.AllowedValues.ToArray()
                : null;

            if (definition.Status != ParamDefinitionStatus.Active)
            {
                parameterValidations.Add(new ParameterValidationItem(
                    paramName,
                    ParameterValidationStatus.DefinitionInactive,
                    value,
                    definition.ValueType,
                    actualType,
                    expectedAllowedValues,
                    definition.Precision,
                    lastResolution?.SourceLayerKey,
                    lastResolution?.RuleSetReference,
                    true,
                    HostParameterValidationReasonCodes.DefinitionInactive,
                    $"Parameter definition '{paramName}' is not active (status: {definition.Status})."));
                continue;
            }

            if (!TryNormalizeValue(value, definition.ValueType, out var normalized))
            {
                parameterValidations.Add(new ParameterValidationItem(
                    paramName,
                    ParameterValidationStatus.TypeMismatch,
                    value,
                    definition.ValueType,
                    actualType,
                    expectedAllowedValues,
                    definition.Precision,
                    lastResolution?.SourceLayerKey,
                    lastResolution?.RuleSetReference,
                    true,
                    HostParameterValidationReasonCodes.TypeMismatch,
                    $"Value of type '{actualType}' is not compatible with expected type '{definition.ValueType}'."));
                continue;
            }

            if (definition.AllowedValues.Count > 0 &&
                !definition.AllowedValues.Any(allowed =>
                    AllowedValueMatches(allowed, normalized, definition.ValueType)))
            {
                parameterValidations.Add(new ParameterValidationItem(
                    paramName,
                    ParameterValidationStatus.AllowedValueViolation,
                    value,
                    definition.ValueType,
                    actualType,
                    expectedAllowedValues,
                    definition.Precision,
                    lastResolution?.SourceLayerKey,
                    lastResolution?.RuleSetReference,
                    true,
                    HostParameterValidationReasonCodes.AllowedValueViolation,
                    $"Value '{value}' is not within allowed values of parameter '{paramName}'."));
                continue;
            }

            if (definition.ValueType == ParamValueType.Number &&
                definition.Precision is int expectedPrecision &&
                normalized is decimal decimalValue &&
                GetDecimalScale(decimalValue) > expectedPrecision)
            {
                parameterValidations.Add(new ParameterValidationItem(
                    paramName,
                    ParameterValidationStatus.PrecisionExceeded,
                    value,
                    definition.ValueType,
                    actualType,
                    expectedAllowedValues,
                    expectedPrecision,
                    lastResolution?.SourceLayerKey,
                    lastResolution?.RuleSetReference,
                    true,
                    HostParameterValidationReasonCodes.PrecisionExceeded,
                    $"Value '{value}' exceeds configured precision {expectedPrecision} for parameter '{paramName}'."));
                continue;
            }

            parameterValidations.Add(new ParameterValidationItem(
                paramName,
                ParameterValidationStatus.Valid,
                value,
                definition.ValueType,
                actualType,
                expectedAllowedValues,
                definition.Precision,
                lastResolution?.SourceLayerKey,
                lastResolution?.RuleSetReference,
                false,
                null,
                null));
        }

        var requiresManualReview = requirementValidation.RequiresManualReview ||
                                   parameterValidations.Any(item => item.RequiresManualReview);
        var status = requirementValidation.Status == ValidationStatus.Invalid
            ? ValidationStatus.Invalid
            : requiresManualReview
                ? ValidationStatus.NeedsManualReview
                : ValidationStatus.Valid;

        return new EvaluationValidationResult(
            status,
            requiresManualReview,
            requirementValidation.Items,
            parameterValidations);
    }

    private static bool TryNormalizeValue(object? value, ParamValueType expectedType, out object? normalized)
    {
        normalized = null;
        if (value is null)
            return false;

        switch (expectedType)
        {
            case ParamValueType.String:
                if (value is string text)
                {
                    normalized = text;
                    return true;
                }

                return false;

            case ParamValueType.Number:
                if (TryToDecimal(value, out var decimalValue))
                {
                    normalized = decimalValue;
                    return true;
                }

                return false;

            case ParamValueType.Boolean:
                if (TryToBoolean(value, out var boolValue))
                {
                    normalized = boolValue;
                    return true;
                }

                return false;

            case ParamValueType.Date:
                if (TryToDateTime(value, out var dateValue))
                {
                    normalized = dateValue;
                    return true;
                }

                return false;

            case ParamValueType.List:
                if (value is string)
                    return false;
                if (value is IEnumerable enumerable)
                {
                    normalized = enumerable;
                    return true;
                }

                return false;

            case ParamValueType.Object:
                normalized = value;
                return true;

            default:
                return false;
        }
    }

    private static bool AllowedValueMatches(
        object? allowed,
        object? normalizedActual,
        ParamValueType expectedType)
    {
        if (expectedType is ParamValueType.List or ParamValueType.Object)
        {
            return string.Equals(
                System.Text.Json.JsonSerializer.Serialize(allowed, CoreRuleSetJson.Options),
                System.Text.Json.JsonSerializer.Serialize(normalizedActual, CoreRuleSetJson.Options),
                StringComparison.Ordinal);
        }

        if (!TryNormalizeValue(allowed, expectedType, out var normalizedAllowed))
            return false;

        return expectedType switch
        {
            ParamValueType.String => string.Equals(
                normalizedAllowed as string,
                normalizedActual as string,
                StringComparison.OrdinalIgnoreCase),
            ParamValueType.Number => normalizedAllowed is decimal left &&
                                     normalizedActual is decimal right &&
                                     left == right,
            ParamValueType.Boolean => normalizedAllowed is bool leftBool &&
                                      normalizedActual is bool rightBool &&
                                      leftBool == rightBool,
            ParamValueType.Date => normalizedAllowed is DateTime leftDate &&
                                   normalizedActual is DateTime rightDate &&
                                   leftDate == rightDate,
            _ => Equals(normalizedAllowed, normalizedActual)
        };
    }

    private static bool TryToDecimal(object value, out decimal result)
    {
        switch (value)
        {
            case decimal decimalValue:
                result = decimalValue;
                return true;
            case byte or sbyte or short or ushort or int or uint or long or ulong:
                result = Convert.ToDecimal(value, CultureInfo.InvariantCulture);
                return true;
            case float or double:
                try
                {
                    result = Convert.ToDecimal(value, CultureInfo.InvariantCulture);
                    return true;
                }
                catch (OverflowException)
                {
                    result = 0;
                    return false;
                }
            case string text when decimal.TryParse(
                text,
                NumberStyles.Number,
                CultureInfo.InvariantCulture,
                out var parsed):
                result = parsed;
                return true;
            default:
                result = 0;
                return false;
        }
    }

    private static bool TryToBoolean(object value, out bool result)
    {
        switch (value)
        {
            case bool boolValue:
                result = boolValue;
                return true;
            case string text when bool.TryParse(text, out var parsed):
                result = parsed;
                return true;
            default:
                result = false;
                return false;
        }
    }

    private static bool TryToDateTime(object value, out DateTime result)
    {
        switch (value)
        {
            case DateTime dateTime:
                result = dateTime;
                return true;
            case DateTimeOffset dateTimeOffset:
                result = dateTimeOffset.UtcDateTime;
                return true;
            case DateOnly dateOnly:
                result = dateOnly.ToDateTime(TimeOnly.MinValue);
                return true;
            case string text when DateTime.TryParse(
                text,
                CultureInfo.InvariantCulture,
                DateTimeStyles.AllowWhiteSpaces | DateTimeStyles.RoundtripKind,
                out var parsed):
                result = parsed;
                return true;
            default:
                result = default;
                return false;
        }
    }

    private static int GetDecimalScale(decimal value)
    {
        var scale = (decimal.GetBits(value)[3] >> 16) & 0x7F;
        while (scale > 0 && value == decimal.Round(value, scale - 1))
            scale--;
        return scale;
    }

    private static RequirementValidationItem ValidateSupplementRequirement(
        EffectiveRequirement requirement,
        object? finalValue,
        IReadOnlyList<ParameterResolution> resolutionsForParam,
        IReadOnlyList<EvaluationPlanLayer> supplementLayers,
        IReadOnlyList<LayerExecutionTrace> layerExecutions)
    {
        var preference = requirement.SourcePreference?.Trim();
        var matchingLayers = string.IsNullOrWhiteSpace(preference)
            ? supplementLayers.ToList()
            : supplementLayers.Where(layer => MatchesScopePreference(layer, preference)).ToList();

        if (matchingLayers.Count == 0)
        {
            var reason = supplementLayers.Count == 0
                ? RequirementMissingReason.SupplementBindingMissing
                : RequirementMissingReason.SupplementPreferenceNotFound;
            var message = reason == RequirementMissingReason.SupplementBindingMissing
                ? "No matching TestItemStandardBinding supplement rule set is configured for this requirement."
                : $"No supplement layer matches SourcePreference '{preference}'.";
            return CreateValidationItem(
                requirement,
                requirement.IsRequired
                    ? RequirementValidationStatus.MissingRequired
                    : RequirementValidationStatus.OptionalNotProduced,
                reason,
                RequirementValueSource.None,
                null,
                null,
                null,
                requirement.IsRequired,
                message);
        }

        var matchingLayerKeys = matchingLayers
            .Select(layer => layer.LayerKey)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var supplementResolutions = resolutionsForParam
            .Where(resolution =>
                resolution.SourceLayerKey is not null &&
                matchingLayerKeys.Contains(resolution.SourceLayerKey))
            .ToList();

        if (supplementResolutions.Count > 0)
        {
            var distinctValues = new List<object?>();
            foreach (var resolution in supplementResolutions)
            {
                if (!distinctValues.Any(existing => Equals(existing, resolution.Value)))
                    distinctValues.Add(resolution.Value);
            }

            if (distinctValues.Count > 1)
            {
                var sourceLayers = string.Join(
                    ", ",
                    supplementResolutions
                        .Select(resolution => resolution.SourceLayerKey)
                        .Distinct(StringComparer.OrdinalIgnoreCase));
                return CreateValidationItem(
                    requirement,
                    RequirementValidationStatus.SupplementConflict,
                    RequirementMissingReason.SupplementConflict,
                    RequirementValueSource.SupplementRule,
                    finalValue,
                    null,
                    null,
                    true,
                    $"Multiple supplement layers produced conflicting values: {sourceLayers}.");
            }

            var lastOverall = resolutionsForParam.LastOrDefault(resolution => resolution.IsSelected);
            var finalFromSupplement = lastOverall?.SourceLayerKey is not null &&
                                      matchingLayerKeys.Contains(lastOverall.SourceLayerKey);
            if (!finalFromSupplement)
            {
                return CreateValidationItem(
                    requirement,
                    requirement.IsRequired
                        ? RequirementValidationStatus.MissingRequired
                        : RequirementValidationStatus.OptionalNotProduced,
                    RequirementMissingReason.SupplementProducedButOverridden,
                    RequirementValueSource.Rule,
                    finalValue,
                    lastOverall?.SourceLayerKey,
                    lastOverall?.RuleSetReference,
                    true,
                    $"Supplement rule produced the value, but final source is '{lastOverall?.SourceLayerKey ?? "<unknown>"}'.");
            }

            var finalResolution = lastOverall!;
            var layerReference = finalResolution.RuleSetReference ??
                                 matchingLayers.FirstOrDefault(layer =>
                                     string.Equals(
                                         layer.LayerKey,
                                         finalResolution.SourceLayerKey,
                                         StringComparison.OrdinalIgnoreCase))?.RuleSetReference;
            return CreateValidationItem(
                requirement,
                RequirementValidationStatus.SatisfiedBySupplementRule,
                RequirementMissingReason.None,
                RequirementValueSource.SupplementRule,
                finalValue,
                finalResolution.SourceLayerKey,
                layerReference,
                false,
                null);
        }

        var missingReason = ClassifySupplementMissingReason(
            requirement.ParamName,
            matchingLayerKeys,
            layerExecutions);
        return CreateValidationItem(
            requirement,
            requirement.IsRequired
                ? RequirementValidationStatus.MissingRequired
                : RequirementValidationStatus.OptionalNotProduced,
            missingReason,
            RequirementValueSource.None,
            null,
            null,
            null,
            requirement.IsRequired,
            $"Matching supplement layers did not produce '{requirement.ParamName}'.");
    }

    private static bool MatchesScopePreference(EvaluationPlanLayer layer, string preference)
    {
        return string.Equals(layer.ScopeKey, preference, StringComparison.OrdinalIgnoreCase) ||
               layer.ScopeKey.EndsWith(":" + preference, StringComparison.OrdinalIgnoreCase) ||
               string.Equals(layer.LayerKey, preference, StringComparison.OrdinalIgnoreCase) ||
               string.Equals(layer.RuleSetReference, preference, StringComparison.OrdinalIgnoreCase);
    }

    private static RequirementMissingReason ClassifyMissingReason(
        string paramName,
        IReadOnlyList<LayerExecutionTrace> executions)
    {
        var failed = false;
        var unknown = false;
        var skipped = false;

        foreach (var execution in executions)
        {
            foreach (var trace in execution.RuleTraces)
            {
                var targetsParam = string.Equals(
                                        trace.ParamName,
                                        paramName,
                                        StringComparison.OrdinalIgnoreCase) ||
                                    trace.Warnings.Any(warning =>
                                        warning.Contains(paramName, StringComparison.OrdinalIgnoreCase));
                if (!targetsParam)
                    continue;

                if (string.Equals(
                        trace.ReasonCode,
                        RuleMatchReasonCodes.RuleExecutionFailed,
                        StringComparison.Ordinal))
                {
                    failed = true;
                }

                if (string.Equals(
                        trace.ReasonCode,
                        RuleMatchReasonCodes.Unknown,
                        StringComparison.Ordinal))
                {
                    unknown = true;
                }

                if (trace.Warnings.Any(warning =>
                        warning.Contains(paramName, StringComparison.OrdinalIgnoreCase) &&
                        warning.Contains("skipped", StringComparison.OrdinalIgnoreCase)))
                {
                    skipped = true;
                }
            }
        }

        if (failed)
            return RequirementMissingReason.RuleExecutionFailed;
        if (unknown)
            return RequirementMissingReason.ConditionUnknown;
        if (skipped)
            return RequirementMissingReason.RequiredAssignmentSkipped;
        return RequirementMissingReason.NoRuleProduced;
    }

    private static RequirementMissingReason ClassifySupplementMissingReason(
        string paramName,
        HashSet<string> matchingLayerKeys,
        IReadOnlyList<LayerExecutionTrace> executions)
    {
        var failed = false;
        var unknown = false;
        foreach (var execution in executions.Where(execution => matchingLayerKeys.Contains(execution.LayerKey)))
        {
            foreach (var trace in execution.RuleTraces)
            {
                var targetsParam = string.Equals(
                                        trace.ParamName,
                                        paramName,
                                        StringComparison.OrdinalIgnoreCase) ||
                                    trace.Warnings.Any(warning =>
                                        warning.Contains(paramName, StringComparison.OrdinalIgnoreCase));
                if (!targetsParam)
                    continue;

                if (string.Equals(
                        trace.ReasonCode,
                        RuleMatchReasonCodes.RuleExecutionFailed,
                        StringComparison.Ordinal) ||
                    trace.Warnings.Any(warning =>
                        warning.Contains(paramName, StringComparison.OrdinalIgnoreCase) &&
                        warning.Contains("skipped", StringComparison.OrdinalIgnoreCase)))
                {
                    failed = true;
                }

                if (string.Equals(
                        trace.ReasonCode,
                        RuleMatchReasonCodes.Unknown,
                        StringComparison.Ordinal))
                {
                    unknown = true;
                }
            }
        }

        if (failed)
            return RequirementMissingReason.SupplementLayerFailed;
        if (unknown)
            return RequirementMissingReason.SupplementConditionUnknown;
        return RequirementMissingReason.SupplementLayerNotMatched;
    }

    private static RequirementValidationItem CreateValidationItem(
        EffectiveRequirement requirement,
        RequirementValidationStatus status,
        RequirementMissingReason reason,
        RequirementValueSource source,
        object? value,
        string? sourceLayerKey,
        string? ruleSetReference,
        bool requiresManualReview,
        string? message)
        => new(
            requirement.GroupKey,
            requirement.ParamName,
            requirement.MissingPolicy,
            requirement.IsRequired,
            status,
            reason,
            source,
            value,
            sourceLayerKey,
            ruleSetReference,
            requiresManualReview,
            message);

    private static Result<EvaluationRequest> NormalizeRequest(EvaluationRequest? request)
    {
        if (request is null)
            return FailRequest("Evaluation request is required.");

        try
        {
            var testItemId = TestItemId.Create(request.TestItemId);
            if (request.StandardIds is null)
                return FailRequest("StandardIds must not be null.");

            var standards = new List<string>();
            var seenStandards = new HashSet<StandardId>();
            foreach (var raw in request.StandardIds)
            {
                var standardId = StandardId.Create(raw);
                if (seenStandards.Add(standardId))
                    standards.Add(standardId.Value);
            }

            string? buyerId = null;
            if (!string.IsNullOrWhiteSpace(request.BuyerId))
                buyerId = BuyerId.Create(request.BuyerId).Value;

            if (request.PackageSelections is null)
                return FailRequest("PackageSelections must not be null.");

            var packages = new List<PackageSelectionInput>();
            foreach (var selection in request.PackageSelections)
            {
                if (selection is null)
                    return FailRequest("Package selection entries must not be null.");
                var packageId = BuyerPackageId.Create(selection.PackageId).Value;
                var lineId = string.IsNullOrWhiteSpace(selection.LineId)
                    ? null
                    : BuyerPackageLineId.Create(selection.LineId).Value;
                packages.Add(new PackageSelectionInput(packageId, lineId));
            }

            if (request.Inputs is null)
                return FailRequest("Inputs must not be null.");
            var inputs = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
            foreach (var pair in request.Inputs)
            {
                if (string.IsNullOrWhiteSpace(pair.Key))
                    return FailRequest("Input parameter names must not be empty.");
                inputs[pair.Key.Trim()] = pair.Value;
            }

            var capabilitySelections = new List<CapabilitySelectionInput>();
            if (request.CapabilitySelections is not null)
            {
                foreach (var selection in request.CapabilitySelections)
                {
                    if (selection is null)
                        return FailRequest("Capability selection entries must not be null.");

                    capabilitySelections.Add(new CapabilitySelectionInput(
                        CapabilityProviderBinding.NormalizeCapability(selection.Capability),
                        CapabilityProviderBinding.NormalizeProviderReference(selection.ProviderReference)));
                }
            }

            if (!Enum.IsDefined(request.TraceLevel))
                return FailRequest($"TraceLevel '{request.TraceLevel}' is not valid.");

            var overrides = new List<ApplicabilityOverrideDirective>();
            if (request.ApplicabilityOverrides is not null)
            {
                foreach (var directive in request.ApplicabilityOverrides)
                {
                    if (directive is null)
                        return FailRequest("Applicability override entries must not be null.");
                    if (!Enum.IsDefined(directive.TargetType))
                        return FailRequest($"Applicability override target type '{directive.TargetType}' is not valid.");
                    overrides.Add(directive with
                    {
                        TargetKey = string.IsNullOrWhiteSpace(directive.TargetKey) ? null : directive.TargetKey.Trim(),
                        ReasonCode = string.IsNullOrWhiteSpace(directive.ReasonCode) ? null : directive.ReasonCode.Trim(),
                        ReasonText = string.IsNullOrWhiteSpace(directive.ReasonText) ? null : directive.ReasonText.Trim(),
                        AuthorizationReference = string.IsNullOrWhiteSpace(directive.AuthorizationReference)
                            ? null
                            : directive.AuthorizationReference.Trim()
                    });
                }
            }

            return Result<EvaluationRequest>.Ok(new EvaluationRequest
            {
                TestItemId = testItemId.Value,
                StandardIds = standards,
                BuyerId = buyerId,
                PackageSelections = packages,
                Inputs = inputs,
                CapabilitySelections = capabilitySelections,
                ApplicabilityOverrides = overrides,
                TraceLevel = request.TraceLevel,
                ExternalReference = string.IsNullOrWhiteSpace(request.ExternalReference)
                    ? null
                    : request.ExternalReference.Trim()
            });
        }
        catch (DomainException ex)
        {
            return Result<EvaluationRequest>.Fail(
                HostErrorCodes.InvalidRequest,
                ex.Message,
                ex.Code is null ? null : new[] { ex.Code });
        }

        static Result<EvaluationRequest> FailRequest(string message)
            => Result<EvaluationRequest>.Fail(HostErrorCodes.InvalidRequest, message);
    }
}
