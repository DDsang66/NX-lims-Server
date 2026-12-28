using System.Text.Json;
using OdmNx.Host.Application.Contracts;
using OdmNx.Host.Application.Interfaces;
using OdmNx.Host.Application.Services;
using OdmNx.Host.Domain.Aggregates.Policies;
using OdmNx.Host.Domain.Enums;
using OdmNx.Host.Domain.Primitives;
using OdmNx.Host.Domain.ValueObjects;
using OdmNx.ParamEngine.Core.Evaluation;
using OdmNx.ParamEngine.Core.Expressions;

namespace OdmNx.Host.Application.Orchestration;

/// <summary>
/// 适用性解析器：收集 Global/TestItem/Buyer/Standard/StandardFamily/BuyerPackageItem/TestItemStandardBinding
/// 作用域的 Active 适用性策略，使用 Core 条件求值器判定是否命中，并应用已授权的运行期强制适用指令。
/// 普通策略 N/A 优先于普通 Applicable；强制适用保留原始 N/A 决策在覆盖链中。
/// </summary>
public sealed class ApplicabilityResolver : IApplicabilityResolver
{
    private readonly IApplicabilityPolicyRepository _policies;
    private readonly IStandardRepository _standards;
    private readonly IConditionEvaluator _conditionEvaluator;
    private readonly IApplicabilityOverrideAuthorizer? _authorizer;
    private readonly ITestItemStandardBindingRepository? _bindings;
    private readonly IClock? _clock;

    /// <summary>注入适用性策略仓储、标准仓储、Core 条件求值器与可选授权端口/绑定仓储/时钟。</summary>
    public ApplicabilityResolver(
        IApplicabilityPolicyRepository policies,
        IStandardRepository standards,
        IConditionEvaluator conditionEvaluator,
        IApplicabilityOverrideAuthorizer? authorizer = null,
        ITestItemStandardBindingRepository? bindings = null,
        IClock? clock = null)
    {
        _policies = policies ?? throw new ArgumentNullException(nameof(policies));
        _standards = standards ?? throw new ArgumentNullException(nameof(standards));
        _conditionEvaluator = conditionEvaluator ?? throw new ArgumentNullException(nameof(conditionEvaluator));
        _authorizer = authorizer;
        _bindings = bindings;
        _clock = clock;
    }

    /// <summary>解析本次求值的适用性决策与总体结论。</summary>
    public async Task<Result<ApplicabilityResolution>> ResolveAsync(
        EvaluationRequest request,
        PackageSelectionResolution packageSelections,
        CancellationToken cancellationToken = default)
    {
        if (request is null)
            return Fail(HostErrorCodes.InvalidRequest, "Evaluation request is required.");
        if (packageSelections is null)
            return Fail(HostErrorCodes.InvalidRequest, "Package selection resolution is required.");

        TestItemId testItemId;
        List<StandardId> standardIds;
        try
        {
            testItemId = TestItemId.Create(request.TestItemId);
            standardIds = ParseStandardIds(request.StandardIds);
        }
        catch (DomainException ex)
        {
            return Result<ApplicabilityResolution>.Fail(
                HostErrorCodes.InvalidRequest,
                ex.Message,
                ex.Code is null ? null : new[] { ex.Code });
        }

        var diagnostics = new List<EvaluationDiagnostic>();
        var decisions = new List<ApplicabilityDecision>();

        try
        {
            var familyMap = await ResolveFamilyMapAsync(standardIds, cancellationToken);
            var familyIds = familyMap.Values.ToHashSet();
            var policies = await LoadActivePoliciesAsync(
                request,
                testItemId,
                standardIds,
                familyIds,
                packageSelections,
                cancellationToken);

            var conditionValues = RuntimeConditionContextBuilder.Build(request, packageSelections);
            var conditionContext = new ConditionContext(conditionValues);

            foreach (var policy in policies)
            {
                cancellationToken.ThrowIfCancellationRequested();

                var targets = ResolvePolicyTargets(policy, request, testItemId, standardIds, familyMap);
                if (targets.Count == 0)
                    continue;

                var condition = DeserializeCondition(policy);
                if (condition is null)
                {
                    return Fail(
                        HostErrorCodes.DomainRuleViolation,
                        $"Applicability policy '{policy.PolicyKey}' version '{policy.Version}' contains invalid condition JSON.");
                }

                TruthValue truth;
                try
                {
                    truth = _conditionEvaluator.Evaluate(condition, conditionContext);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    return Fail(
                        HostErrorCodes.DomainRuleViolation,
                        $"Applicability policy '{policy.PolicyKey}' condition evaluation failed: {ex.Message}");
                }

                if (truth == TruthValue.Unknown)
                {
                    diagnostics.Add(new EvaluationDiagnostic(
                        HostRuntimeDiagnosticCodes.ApplicabilityConditionUnknown,
                        $"Applicability policy '{policy.PolicyKey}' version '{policy.Version}' evaluated to Unknown and was not triggered.",
                        policy.PolicyKey));
                    continue;
                }

                if (truth != TruthValue.True)
                    continue;

                var outcome = policy.Outcome == ApplicabilityOutcome.NotApplicable
                    ? ApplicabilityDecisionOutcome.NotApplicable
                    : ApplicabilityDecisionOutcome.Applicable;

                foreach (var target in targets)
                {
                    decisions.Add(new ApplicabilityDecision(
                        target.TargetType,
                        target.TargetKey,
                        outcome,
                        policy.ReasonCode,
                        policy.ReasonText,
                        policy.ScopeType,
                        policy.ScopeKey,
                        policy.PolicyKey,
                        policy.Version));
                }
            }

            EnsureDefaultDecisions(decisions, testItemId, standardIds);
            await ApplyOverridesAsync(
                decisions,
                request,
                testItemId,
                standardIds,
                diagnostics,
                cancellationToken);

            var orderedDecisions = decisions
                .OrderBy(decision => decision.TargetType)
                .ThenBy(decision => decision.TargetKey, StringComparer.OrdinalIgnoreCase)
                .ThenBy(decision => decision.SourceScopeType)
                .ThenBy(decision => decision.PolicyKey, StringComparer.OrdinalIgnoreCase)
                .ThenBy(decision => decision.Outcome)
                .ToArray();

            var overallOutcome = CalculateOutcome(orderedDecisions, testItemId, standardIds);
            return Result<ApplicabilityResolution>.Ok(
                new ApplicabilityResolution(orderedDecisions, overallOutcome, diagnostics));
        }
        catch (DomainException ex)
        {
            return Result<ApplicabilityResolution>.Fail(
                HostErrorCodes.DomainRuleViolation,
                ex.Message,
                ex.Code is null ? null : new[] { ex.Code });
        }
    }

    private async Task<List<ApplicabilityPolicy>> LoadActivePoliciesAsync(
        EvaluationRequest request,
        TestItemId testItemId,
        IReadOnlyList<StandardId> standardIds,
        HashSet<StandardFamilyId> familyIds,
        PackageSelectionResolution packageSelections,
        CancellationToken cancellationToken)
    {
        var scopes = new List<(RuleSetScopeType ScopeType, string ScopeKey)>
        {
            (RuleSetScopeType.Global, string.Empty),
            (RuleSetScopeType.TestItem, testItemId.Value)
        };

        if (!string.IsNullOrWhiteSpace(request.BuyerId))
        {
            var buyerId = BuyerId.Create(request.BuyerId);
            scopes.Add((RuleSetScopeType.Buyer, buyerId.Value));
        }

        scopes.AddRange(standardIds.Select(id => (RuleSetScopeType.Standard, id.Value)));
        scopes.AddRange(familyIds.Select(id => (RuleSetScopeType.StandardFamily, id.Value)));

        foreach (var selection in packageSelections.Decisions)
        {
            var lineKey = string.IsNullOrWhiteSpace(selection.PackageLineId) ? "*" : selection.PackageLineId;
            scopes.Add((RuleSetScopeType.BuyerPackageItem, $"{selection.PackageId}:{lineKey}"));
        }

        if (_bindings is not null)
        {
            var activeBindings = await _bindings.ListByTestItemAsync(testItemId, cancellationToken);
            foreach (var binding in activeBindings.Where(item => item.Status == ScopeStatus.Active))
            {
                var targetKey = binding.StandardId?.Value ?? binding.StandardFamilyId?.Value;
                if (string.IsNullOrWhiteSpace(targetKey))
                    continue;

                var matchesStandard = binding.StandardId is not null &&
                                      standardIds.Any(id => string.Equals(
                                          id.Value,
                                          binding.StandardId.Value,
                                          StringComparison.OrdinalIgnoreCase));
                var matchesFamily = binding.StandardFamilyId is not null &&
                                    familyIds.Any(id => string.Equals(
                                        id.Value,
                                        binding.StandardFamilyId.Value,
                                        StringComparison.OrdinalIgnoreCase));
                if (!matchesStandard && !matchesFamily)
                    continue;

                scopes.Add((
                    RuleSetScopeType.TestItemStandardBinding,
                    $"{testItemId.Value}:{targetKey}"));
            }
        }

        var distinctScopes = scopes
            .GroupBy(scope => $"{(int)scope.ScopeType}|{scope.ScopeKey}")
            .Select(group => group.First())
            .ToList();

        var byId = new Dictionary<Guid, ApplicabilityPolicy>();
        foreach (var scope in distinctScopes)
        {
            var policies = await _policies.ListByScopeAsync(scope.ScopeType, scope.ScopeKey, cancellationToken);
            foreach (var policy in policies)
            {
                if (policy.Status == ScopeStatus.Active)
                    byId[policy.Id] = policy;
            }
        }

        return byId.Values
            .OrderBy(policy => policy.ScopeType)
            .ThenBy(policy => policy.ScopeKey, StringComparer.OrdinalIgnoreCase)
            .ThenBy(policy => policy.PolicyKey, StringComparer.OrdinalIgnoreCase)
            .ThenBy(policy => policy.Version, StringComparer.Ordinal)
            .ToList();
    }

    private static List<(ApplicabilityTargetType TargetType, string TargetKey)> ResolvePolicyTargets(
        ApplicabilityPolicy policy,
        EvaluationRequest request,
        TestItemId testItemId,
        IReadOnlyList<StandardId> standardIds,
        IReadOnlyDictionary<StandardId, StandardFamilyId> standardFamilyMap)
    {
        var targets = new List<(ApplicabilityTargetType, string)>();
        var targetKey = policy.TargetKey?.Trim();

        switch (policy.TargetType)
        {
            case ApplicabilityTargetType.TestItem:
                if (!string.IsNullOrWhiteSpace(targetKey) &&
                    !string.Equals(targetKey, request.TestItemId.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    return targets;
                }

                targets.Add((ApplicabilityTargetType.TestItem, testItemId.Value));
                break;

            case ApplicabilityTargetType.Standard:
                if (!string.IsNullOrWhiteSpace(targetKey))
                {
                    var matched = standardIds.FirstOrDefault(id =>
                        string.Equals(id.Value, targetKey, StringComparison.OrdinalIgnoreCase));
                    if (matched is not null)
                        targets.Add((ApplicabilityTargetType.Standard, matched.Value));
                    return targets;
                }

                if (policy.ScopeType == RuleSetScopeType.Standard)
                {
                    var matched = standardIds.FirstOrDefault(id =>
                        string.Equals(id.Value, policy.ScopeKey, StringComparison.OrdinalIgnoreCase));
                    if (matched is not null)
                        targets.Add((ApplicabilityTargetType.Standard, matched.Value));
                }
                else if (policy.ScopeType == RuleSetScopeType.StandardFamily)
                {
                    foreach (var standardId in standardIds)
                    {
                        if (standardFamilyMap.TryGetValue(standardId, out var familyId) &&
                            string.Equals(familyId.Value, policy.ScopeKey, StringComparison.OrdinalIgnoreCase))
                        {
                            targets.Add((ApplicabilityTargetType.Standard, standardId.Value));
                        }
                    }
                }
                else if (policy.ScopeType == RuleSetScopeType.TestItemStandardBinding)
                {
                    var separator = policy.ScopeKey.IndexOf(':');
                    var scopeTarget = separator >= 0 && separator < policy.ScopeKey.Length - 1
                        ? policy.ScopeKey[(separator + 1)..]
                        : null;
                    if (!string.IsNullOrWhiteSpace(scopeTarget))
                    {
                        foreach (var standardId in standardIds)
                        {
                            var matchesStandard = string.Equals(
                                standardId.Value,
                                scopeTarget,
                                StringComparison.OrdinalIgnoreCase);
                            var matchesFamily = standardFamilyMap.TryGetValue(standardId, out var familyId) &&
                                                string.Equals(
                                                    familyId.Value,
                                                    scopeTarget,
                                                    StringComparison.OrdinalIgnoreCase);
                            if (matchesStandard || matchesFamily)
                                targets.Add((ApplicabilityTargetType.Standard, standardId.Value));
                        }
                    }
                }

                break;

            case ApplicabilityTargetType.RequirementGroup:
                if (!string.IsNullOrWhiteSpace(targetKey))
                    targets.Add((ApplicabilityTargetType.RequirementGroup, targetKey));
                break;

            case ApplicabilityTargetType.Parameter:
                if (!string.IsNullOrWhiteSpace(targetKey))
                    targets.Add((ApplicabilityTargetType.Parameter, targetKey));
                break;
        }

        return targets;
    }

    private static void EnsureDefaultDecisions(
        List<ApplicabilityDecision> decisions,
        TestItemId testItemId,
        IReadOnlyList<StandardId> standardIds)
    {
        EnsureDefault(decisions, ApplicabilityTargetType.TestItem, testItemId.Value);
        foreach (var standardId in standardIds)
            EnsureDefault(decisions, ApplicabilityTargetType.Standard, standardId.Value);
    }

    private static void EnsureDefault(
        List<ApplicabilityDecision> decisions,
        ApplicabilityTargetType targetType,
        string targetKey)
    {
        var exists = decisions.Any(decision =>
            decision.TargetType == targetType &&
            string.Equals(decision.TargetKey, targetKey, StringComparison.OrdinalIgnoreCase));
        if (exists)
            return;

        decisions.Add(new ApplicabilityDecision(
            targetType,
            targetKey,
            ApplicabilityDecisionOutcome.Applicable,
            "DEFAULT_APPLICABLE",
            "No applicability policy matched; default applicable.",
            null,
            null,
            null,
            null));
    }

    private async Task ApplyOverridesAsync(
        List<ApplicabilityDecision> decisions,
        EvaluationRequest request,
        TestItemId testItemId,
        IReadOnlyList<StandardId> standardIds,
        List<EvaluationDiagnostic> diagnostics,
        CancellationToken cancellationToken)
    {
        if (request.ApplicabilityOverrides is null)
            return;

        foreach (var directive in request.ApplicabilityOverrides)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (directive is null || !directive.ForceApplicable)
            {
                diagnostics.Add(new EvaluationDiagnostic(
                    HostRuntimeDiagnosticCodes.ApplicabilityOverrideTargetInvalid,
                    "Only ForceApplicable runtime directives are supported."));
                continue;
            }

            var targetKey = ResolveOverrideTargetKey(directive, request, testItemId, standardIds);
            if (targetKey is null)
            {
                diagnostics.Add(new EvaluationDiagnostic(
                    HostRuntimeDiagnosticCodes.ApplicabilityOverrideTargetInvalid,
                    $"Applicability override target '{directive.TargetType}:{directive.TargetKey}' is incomplete or does not match the request.",
                    directive.TargetKey));
                continue;
            }

            var authorization = await ResolveAuthorizationAsync(
                request,
                directive,
                targetKey,
                cancellationToken);
            if (!authorization.IsAuthorized)
            {
                diagnostics.Add(new EvaluationDiagnostic(
                    HostRuntimeDiagnosticCodes.ApplicabilityOverrideUnauthorized,
                    string.IsNullOrWhiteSpace(authorization.Reason)
                        ? $"Applicability override for '{directive.TargetType}:{targetKey}' was not authorized and was ignored."
                        : $"Applicability override for '{directive.TargetType}:{targetKey}' was not authorized and was ignored: {authorization.Reason}",
                    targetKey));
                continue;
            }

            var matches = decisions
                .Where(decision =>
                    decision.TargetType == directive.TargetType &&
                    string.Equals(decision.TargetKey, targetKey, StringComparison.OrdinalIgnoreCase) &&
                    decision.Outcome == ApplicabilityDecisionOutcome.NotApplicable)
                .ToList();

            if (matches.Count == 0)
            {
                diagnostics.Add(new EvaluationDiagnostic(
                    HostRuntimeDiagnosticCodes.ApplicabilityOverrideNoEffect,
                    $"Applicability override for '{directive.TargetType}:{targetKey}' has no matching NotApplicable decision.",
                    targetKey));
                continue;
            }

            foreach (var match in matches)
            {
                decisions.Remove(match);
                decisions.Add(new ApplicabilityDecision(
                    match.TargetType,
                    match.TargetKey,
                    ApplicabilityDecisionOutcome.ForcedApplicable,
                    directive.ReasonCode ?? "FORCED_APPLICABLE",
                    directive.ReasonText ?? "Applicability overridden by runtime directive.",
                    match.SourceScopeType,
                    match.SourceScopeKey,
                    match.PolicyKey,
                    match.PolicyVersion,
                    match,
                    directive.ReasonCode,
                    directive.ReasonText,
                    authorization.AuthorizationReference,
                    authorization.AuthorizedBy,
                    authorization.AuthorizationMethod,
                    authorization.AuthorizedAtUtc));
            }
        }
    }

    private async Task<ApplicabilityOverrideAuthorization> ResolveAuthorizationAsync(
        EvaluationRequest request,
        ApplicabilityOverrideDirective directive,
        string targetKey,
        CancellationToken cancellationToken)
    {
        if (_authorizer is not null)
        {
            try
            {
                var result = await _authorizer.AuthorizeAsync(
                    new ApplicabilityOverrideAuthorizationContext(request, directive, targetKey),
                    cancellationToken);
                if (result.IsFailure)
                {
                    return new ApplicabilityOverrideAuthorization(
                        false,
                        Reason: result.Error?.Message ?? "Authorization port failed.");
                }

                var authorization = result.Value!;
                var reference = string.IsNullOrWhiteSpace(authorization.AuthorizationReference)
                    ? directive.AuthorizationReference?.Trim()
                    : authorization.AuthorizationReference;
                var method = string.IsNullOrWhiteSpace(authorization.AuthorizationMethod)
                    ? "AuthorizationPort"
                    : authorization.AuthorizationMethod;
                var authorizedAtUtc = authorization.AuthorizedAtUtc ?? _clock?.UtcNow;
                return authorization with
                {
                    AuthorizationReference = string.IsNullOrWhiteSpace(reference) ? null : reference,
                    AuthorizationMethod = method,
                    AuthorizedAtUtc = authorizedAtUtc
                };
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                return new ApplicabilityOverrideAuthorization(
                    false,
                    Reason: $"Authorization port failed: {ex.Message}");
            }
        }

        if (!directive.IsAuthorized)
        {
            return new ApplicabilityOverrideAuthorization(
                false,
                Reason: "Caller assertion is not authorized.");
        }

        var callerReference = directive.AuthorizationReference?.Trim();
        if (string.IsNullOrWhiteSpace(callerReference))
        {
            return new ApplicabilityOverrideAuthorization(
                false,
                Reason: "AuthorizationReference is required when using caller authorization assertion.");
        }

        return new ApplicabilityOverrideAuthorization(
            true,
            callerReference,
            AuthorizedBy: null,
            AuthorizationMethod: "CallerAssertion",
            AuthorizedAtUtc: _clock?.UtcNow);
    }

    private static string? ResolveOverrideTargetKey(
        ApplicabilityOverrideDirective directive,
        EvaluationRequest request,
        TestItemId testItemId,
        IReadOnlyList<StandardId> standardIds)
    {
        var key = directive.TargetKey?.Trim();
        switch (directive.TargetType)
        {
            case ApplicabilityTargetType.TestItem:
                if (string.IsNullOrWhiteSpace(key))
                    return testItemId.Value;
                return string.Equals(key, request.TestItemId.Trim(), StringComparison.OrdinalIgnoreCase)
                    ? testItemId.Value
                    : null;

            case ApplicabilityTargetType.Standard:
                if (string.IsNullOrWhiteSpace(key))
                    return null;
                var standard = standardIds.FirstOrDefault(id =>
                    string.Equals(id.Value, key, StringComparison.OrdinalIgnoreCase));
                return standard?.Value;

            case ApplicabilityTargetType.RequirementGroup:
            case ApplicabilityTargetType.Parameter:
                return string.IsNullOrWhiteSpace(key) ? null : key;

            default:
                return null;
        }
    }

    private static EvaluationOutcome CalculateOutcome(
        IReadOnlyList<ApplicabilityDecision> decisions,
        TestItemId testItemId,
        IReadOnlyList<StandardId> standardIds)
    {
        var testItemOutcome = GetTargetOutcome(
            decisions,
            ApplicabilityTargetType.TestItem,
            testItemId.Value);

        if (testItemOutcome == ApplicabilityDecisionOutcome.NotApplicable)
            return EvaluationOutcome.NotApplicable;

        var standardOutcomes = standardIds
            .Select(id => GetTargetOutcome(decisions, ApplicabilityTargetType.Standard, id.Value))
            .ToList();

        if (standardOutcomes.Count > 0)
        {
            var notApplicableCount = standardOutcomes.Count(outcome =>
                outcome == ApplicabilityDecisionOutcome.NotApplicable);
            if (notApplicableCount == standardOutcomes.Count)
                return EvaluationOutcome.NotApplicable;
            if (notApplicableCount > 0)
                return EvaluationOutcome.PartiallyNotApplicable;
        }

        if (decisions.Any(decision => decision.Outcome == ApplicabilityDecisionOutcome.ForcedApplicable))
            return EvaluationOutcome.ForcedCompleted;

        return EvaluationOutcome.Completed;
    }

    private static ApplicabilityDecisionOutcome GetTargetOutcome(
        IReadOnlyList<ApplicabilityDecision> decisions,
        ApplicabilityTargetType targetType,
        string targetKey)
    {
        var matches = decisions
            .Where(decision =>
                decision.TargetType == targetType &&
                string.Equals(decision.TargetKey, targetKey, StringComparison.OrdinalIgnoreCase))
            .ToList();

        if (matches.Any(decision => decision.Outcome == ApplicabilityDecisionOutcome.NotApplicable))
            return ApplicabilityDecisionOutcome.NotApplicable;
        if (matches.Any(decision => decision.Outcome == ApplicabilityDecisionOutcome.ForcedApplicable))
            return ApplicabilityDecisionOutcome.ForcedApplicable;
        return ApplicabilityDecisionOutcome.Applicable;
    }

    private async Task<Dictionary<StandardId, StandardFamilyId>> ResolveFamilyMapAsync(
        IReadOnlyList<StandardId> standardIds,
        CancellationToken cancellationToken)
    {
        var map = new Dictionary<StandardId, StandardFamilyId>();
        foreach (var standardId in standardIds)
        {
            var standard = await _standards.GetByIdAsync(standardId, cancellationToken);
            if (standard?.FamilyId is not null)
                map[standardId] = standard.FamilyId;
        }

        return map;
    }

    private static ConditionNode? DeserializeCondition(ApplicabilityPolicy policy)
    {
        try
        {
            return JsonSerializer.Deserialize<ConditionNode>(policy.ConditionJson, CoreRuleSetJson.Options);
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

    private static Result<ApplicabilityResolution> Fail(string code, string message)
        => Result<ApplicabilityResolution>.Fail(code, message);
}
