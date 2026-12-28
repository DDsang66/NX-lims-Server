using OdmNx.Host.Application.Contracts;
using OdmNx.ParamEngine.Core.Evaluation;

namespace OdmNx.Host.Application.Exchange;

/// <summary>内部运行模型 ↔ 外部交换协议 DTO 映射器（v1）。</summary>
public static class EvaluationExchangeMapper
{
    /// <summary>内部请求 → 外部请求 DTO。</summary>
    public static EvaluationExchangeRequestV1 ToExternal(EvaluationRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return new EvaluationExchangeRequestV1
        {
            ContractVersion = HostEvaluationExchangeContract.CurrentVersion,
            TestItemId = request.TestItemId,
            StandardIds = request.StandardIds.ToArray(),
            BuyerId = request.BuyerId,
            PackageSelections = request.PackageSelections
                .Select(item => new EvaluationExchangePackageSelectionInputV1(item.PackageId, item.LineId))
                .ToArray(),
            Inputs = new Dictionary<string, object?>(request.Inputs, StringComparer.OrdinalIgnoreCase),
            CapabilitySelections = request.CapabilitySelections
                .Select(item => new EvaluationExchangeCapabilitySelectionInputV1(item.Capability, item.ProviderReference))
                .ToArray(),
            ApplicabilityOverrides = request.ApplicabilityOverrides
                .Select(item => new EvaluationExchangeApplicabilityOverrideDirectiveV1(
                    item.TargetType,
                    item.TargetKey,
                    item.ForceApplicable,
                    item.ReasonCode,
                    item.ReasonText,
                    item.AuthorizationReference,
                    item.IsAuthorized))
                .ToArray(),
            TraceLevel = request.TraceLevel.ToString(),
            ExternalReference = request.ExternalReference
        };
    }

    /// <summary>外部请求 DTO → 内部请求（traceLevel 已由 codec 解析）。</summary>
    public static EvaluationRequest ToInternal(
        EvaluationExchangeRequestV1 request,
        EvaluationTraceLevel traceLevel)
    {
        ArgumentNullException.ThrowIfNull(request);
        var inputs = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        if (request.Inputs is not null)
        {
            foreach (var pair in request.Inputs)
                inputs[pair.Key] = pair.Value;
        }

        return new EvaluationRequest
        {
            TestItemId = request.TestItemId ?? string.Empty,
            StandardIds = (request.StandardIds ?? Array.Empty<string>()).ToArray(),
            BuyerId = request.BuyerId,
            PackageSelections = (request.PackageSelections ?? Array.Empty<EvaluationExchangePackageSelectionInputV1>())
                .Where(item => item is not null)
                .Select(item => new PackageSelectionInput(item.PackageId, item.LineId))
                .ToArray(),
            Inputs = inputs,
            CapabilitySelections = (request.CapabilitySelections ?? Array.Empty<EvaluationExchangeCapabilitySelectionInputV1>())
                .Where(item => item is not null)
                .Select(item => new CapabilitySelectionInput(item.Capability, item.ProviderReference))
                .ToArray(),
            ApplicabilityOverrides = (request.ApplicabilityOverrides ?? Array.Empty<EvaluationExchangeApplicabilityOverrideDirectiveV1>())
                .Where(item => item is not null)
                .Select(item => new ApplicabilityOverrideDirective(
                    item.TargetType,
                    item.TargetKey,
                    item.ForceApplicable,
                    item.ReasonCode,
                    item.ReasonText,
                    item.AuthorizationReference,
                    item.IsAuthorized))
                .ToArray(),
            TraceLevel = traceLevel,
            ExternalReference = request.ExternalReference
        };
    }

    /// <summary>内部结果 → 外部结果 DTO。</summary>
    public static EvaluationExchangeResultV1 ToExternal(EvaluationRunResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        return new EvaluationExchangeResultV1
        {
            RunId = result.RunId,
            Outcome = result.Outcome,
            TestItemId = result.TestItemId,
            StandardIds = result.StandardIds.ToArray(),
            BuyerId = result.BuyerId,
            PackageSelections = result.PackageSelections.Select(ToExternal).ToArray(),
            ApplicabilityDecisions = result.ApplicabilityDecisions.Select(ToExternal).ToArray(),
            Plan = result.Plan is null ? null : ToExternal(result.Plan),
            Validation = ToExternal(result.Validation),
            Parameters = new Dictionary<string, object?>(result.Parameters, StringComparer.OrdinalIgnoreCase),
            ParameterResolutions = result.ParameterResolutions.Select(ToExternal).ToArray(),
            LayerExecutions = result.LayerExecutions.Select(ToExternal).ToArray(),
            Diagnostics = result.Diagnostics.Select(ToExternal).ToArray(),
            ExternalReference = result.ExternalReference,
            EvaluatedAtUtc = result.EvaluatedAtUtc
        };
    }

    /// <summary>内部结果 → 成功响应信封。</summary>
    public static EvaluationExchangeSuccessResponseV1 ToSuccessResponse(EvaluationRunResult result)
        => new()
        {
            ContractVersion = HostEvaluationExchangeContract.CurrentVersion,
            Success = true,
            Data = ToExternal(result)
        };

    /// <summary>应用错误 → 失败响应信封。</summary>
    public static EvaluationExchangeErrorResponseV1 ToErrorResponse(ApplicationError error)
    {
        ArgumentNullException.ThrowIfNull(error);
        return new EvaluationExchangeErrorResponseV1
        {
            ContractVersion = HostEvaluationExchangeContract.CurrentVersion,
            Success = false,
            Error = new EvaluationExchangeErrorV1(error.Code, error.Message, error.Details.ToArray())
        };
    }

    private static EvaluationExchangePackageSelectionDecisionV1 ToExternal(PackageSelectionDecision decision)
        => new(
            decision.PackageId,
            decision.PackageVersion,
            decision.PackageLineId,
            decision.MenuName,
            decision.RuleSetRef,
            decision.Priority,
            decision.IsDefault,
            decision.SelectedBy,
            decision.TestItemId);

    private static EvaluationExchangeApplicabilityDecisionV1 ToExternal(ApplicabilityDecision decision)
        => new(
            decision.TargetType,
            decision.TargetKey,
            decision.Outcome,
            decision.ReasonCode,
            decision.ReasonText,
            decision.SourceScopeType,
            decision.SourceScopeKey,
            decision.PolicyKey,
            decision.PolicyVersion,
            decision.OverriddenDecision is null ? null : ToExternal(decision.OverriddenDecision),
            decision.OverrideReasonCode,
            decision.OverrideReasonText,
            decision.AuthorizationReference,
            decision.AuthorizedBy,
            decision.AuthorizationMethod,
            decision.AuthorizedAtUtc);

    private static EvaluationExchangeDiagnosticV1 ToExternal(EvaluationDiagnostic diagnostic)
        => new(diagnostic.Code, diagnostic.Message, diagnostic.Target);

    private static EvaluationExchangePlanSnapshotV1 ToExternal(EvaluationPlanSnapshot plan)
        => new()
        {
            Layers = plan.Layers.Select(ToExternal).ToArray(),
            Requirements = plan.Requirements.Select(ToExternal).ToArray(),
            Diagnostics = plan.Diagnostics.Select(ToExternal).ToArray(),
            CapabilityProviderDecisions = plan.CapabilityProviderDecisions.Select(ToExternal).ToArray(),
            HiddenConditionParameters = plan.HiddenConditionParameters.ToArray()
        };

    private static EvaluationExchangePlanLayerV1 ToExternal(EvaluationPlanLayer layer)
        => new()
        {
            LayerKey = layer.LayerKey,
            ScopeType = layer.ScopeType,
            ScopeKey = layer.ScopeKey,
            RuleSetReference = layer.RuleSetReference,
            Stage = layer.Stage,
            IsControlLayer = layer.IsControlLayer,
            Dependencies = layer.Dependencies.ToArray(),
            ProvidedParameters = layer.ProvidedParameters.ToArray(),
            RequiredInputs = layer.RequiredInputs.ToArray(),
            PackageId = layer.PackageId,
            PackageLineId = layer.PackageLineId,
            Order = layer.Order,
            SourcePriority = layer.SourcePriority,
            SourceKind = layer.SourceKind,
            SealedParameters = layer.SealedParameters.ToArray(),
            HiddenConditionParameters = layer.HiddenConditionParameters.ToArray()
        };

    private static EvaluationExchangeEffectiveRequirementV1 ToExternal(EffectiveRequirement requirement)
        => new(
            requirement.GroupKey,
            requirement.GroupDisplayName,
            requirement.Role,
            requirement.ParamName,
            requirement.IsRequired,
            requirement.MissingPolicy,
            requirement.DefaultValue,
            requirement.SourcePreference,
            requirement.IsNotApplicable,
            requirement.IsSealed,
            requirement.SourcePrecedence?.ToArray(),
            requirement.IsEligibleAsCondition);

    private static EvaluationExchangeCapabilityProviderDecisionV1 ToExternal(CapabilityProviderDecision decision)
        => new(
            decision.Capability,
            decision.SelectedProviderReference,
            decision.SelectedKind,
            decision.SelectedScopeKey,
            decision.RuleSetReference,
            decision.SelectionSource,
            decision.Candidates.Select(candidate => new EvaluationExchangeCapabilityProviderCandidateDecisionV1(
                candidate.ProviderReference,
                candidate.Kind,
                candidate.ScopeKey,
                candidate.Status,
                candidate.RuleSetReference,
                candidate.Eligible,
                candidate.RejectionReason)).ToArray());

    private static EvaluationExchangeValidationResultV1 ToExternal(EvaluationValidationResult validation)
        => new()
        {
            Status = validation.Status,
            RequiresManualReview = validation.RequiresManualReview,
            Items = validation.Items.Select(item => new EvaluationExchangeRequirementValidationItemV1(
                item.GroupKey,
                item.ParamName,
                item.MissingPolicy,
                item.IsRequired,
                item.Status,
                item.MissingReason,
                item.Source,
                item.Value,
                item.SourceLayerKey,
                item.RuleSetReference,
                item.RequiresManualReview,
                item.Message)).ToArray(),
            ParameterValidations = validation.ParameterValidations.Select(item => new EvaluationExchangeParameterValidationItemV1(
                item.ParamName,
                item.Status,
                item.Value,
                item.ExpectedType,
                item.ActualType,
                item.ExpectedAllowedValues?.ToArray(),
                item.ExpectedPrecision,
                item.SourceLayerKey,
                item.RuleSetReference,
                item.RequiresManualReview,
                item.ReasonCode,
                item.Message)).ToArray(),
            SourceConflicts = validation.SourceConflicts.Select(item => new EvaluationExchangeParameterSourceConflictV1(
                item.ParamName,
                item.SelectedSourceLayerKey,
                item.SelectedValue,
                item.ConflictingSourceLayerKey,
                item.ConflictingRuleSetReference,
                item.ConflictingValue,
                item.ReasonCode,
                item.Message)).ToArray()
        };

    private static EvaluationExchangeParameterResolutionV1 ToExternal(ParameterResolution resolution)
        => new(
            resolution.ParamName,
            resolution.Value,
            resolution.SourceLayerKey,
            resolution.ScopeType,
            resolution.ScopeKey,
            resolution.RuleSetReference,
            resolution.IsSealed,
            resolution.IsSelected,
            resolution.RejectionReason,
            resolution.SourcePriority,
            resolution.IsEligibleAsCondition);

    private static EvaluationExchangeLayerExecutionTraceV1 ToExternal(LayerExecutionTrace execution)
        => new(
            execution.LayerKey,
            execution.ScopeType,
            execution.ScopeKey,
            execution.RuleSetReference,
            execution.AssignedParameters.ToArray(),
            execution.RuleTraces.Select(trace => new EvaluationExchangeRuleMatchTraceV1(
                trace.RuleId,
                trace.ParamName,
                trace.Priority,
                trace.ConditionResult.ToString(),
                trace.Matched,
                trace.AssignedParameters.ToArray(),
                trace.Warnings.ToArray(),
                trace.ReasonCode,
                trace.Reason)).ToArray());
}
