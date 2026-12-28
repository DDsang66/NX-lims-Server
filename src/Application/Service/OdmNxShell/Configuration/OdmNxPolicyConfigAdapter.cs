using NX_lims_Softlines_Command_System.src.Application.Contract.DTOs.OdmNxConfiguration;
using NX_lims_Softlines_Command_System.src.Application.Interface;
using HostContracts = OdmNx.Host.Application.Contracts;
using HostEnums = OdmNx.Host.Domain.Enums;
using HostInterfaces = OdmNx.Host.Application.Interfaces;
using OldShare = NX_lims_Softlines_Command_System.src.Domain.Share;

namespace NX_lims_Softlines_Command_System.src.Application.Service.OdmNxShell.Configuration
{
    /// <summary>
    /// 旧 Web Shell 的绑定与策略配置 Adapter：旧侧 DTO → Host.Application Command/DTO。
    /// </summary>
    internal sealed class OdmNxPolicyConfigAdapter : IOdmNxPolicyConfigPort
    {
        private readonly HostInterfaces.ITestItemStandardBindingService _bindings;
        private readonly HostInterfaces.IRequirementPolicyService _requirementPolicies;
        private readonly HostInterfaces.IApplicabilityPolicyService _applicabilityPolicies;

        public OdmNxPolicyConfigAdapter(
            HostInterfaces.ITestItemStandardBindingService bindings,
            HostInterfaces.IRequirementPolicyService requirementPolicies,
            HostInterfaces.IApplicabilityPolicyService applicabilityPolicies)
        {
            _bindings = bindings ?? throw new ArgumentNullException(nameof(bindings));
            _requirementPolicies = requirementPolicies ?? throw new ArgumentNullException(nameof(requirementPolicies));
            _applicabilityPolicies = applicabilityPolicies ?? throw new ArgumentNullException(nameof(applicabilityPolicies));
        }

        // ===== TestItemStandardBinding =====

        public async Task<OldShare.Result<IReadOnlyList<OdmNxBindingView>>> ListBindingsByTestItemAsync(
            string testItemId,
            CancellationToken ct = default)
        {
            var result = await _bindings.ListByTestItemAsync(testItemId, ct);
            if (result.IsFailure)
                return ToOldFailure<IReadOnlyList<OdmNxBindingView>>(result.Error!);
            return OldShare.Result<IReadOnlyList<OdmNxBindingView>>.Ok(
                result.Value!.Select(MapBinding).ToArray());
        }

        public async Task<OldShare.Result<OdmNxBindingView>> GetBindingAsync(Guid id, CancellationToken ct = default)
            => MapSingle(await _bindings.GetAsync(id, ct), MapBinding);

        public async Task<OldShare.Result<OdmNxBindingView>> CreateBindingAsync(
            OdmNxCreateBindingRequest request,
            CancellationToken ct = default)
        {
            if (request is null)
                return InvalidRequest<OdmNxBindingView>("CreateBinding request is required.");
            if (!TryParseEnum<HostEnums.ScopeStatus>(request.Status, out var status))
                return InvalidEnum<OdmNxBindingView>("binding status", request.Status);

            var result = await _bindings.CreateAsync(
                new HostContracts.CreateTestItemStandardBindingCommand(
                    request.TestItemId,
                    request.StandardId,
                    request.StandardFamilyId,
                    request.SupplementRuleSetRef,
                    request.ProducerPreference,
                    request.Priority,
                    status,
                    request.EffectiveDateUtc,
                    ToHostCapabilityBindings(request.CapabilityBindings)),
                ct);
            return MapSingle(result, MapBinding);
        }

        public async Task<OldShare.Result<OdmNxBindingView>> UpdateBindingAsync(
            OdmNxUpdateBindingRequest request,
            CancellationToken ct = default)
        {
            if (request is null)
                return InvalidRequest<OdmNxBindingView>("UpdateBinding request is required.");
            if (!TryParseEnum<HostEnums.ScopeStatus>(request.Status, out var status))
                return InvalidEnum<OdmNxBindingView>("binding status", request.Status);

            var result = await _bindings.UpdateAsync(
                new HostContracts.UpdateTestItemStandardBindingCommand(
                    request.Id,
                    request.StandardId,
                    request.StandardFamilyId,
                    request.SupplementRuleSetRef,
                    request.ProducerPreference,
                    request.Priority,
                    status,
                    request.EffectiveDateUtc,
                    ToHostCapabilityBindings(request.CapabilityBindings)),
                ct);
            return MapSingle(result, MapBinding);
        }

        public async Task<OldShare.Result<OdmNxBindingView>> ChangeBindingStatusAsync(
            Guid id,
            string status,
            CancellationToken ct = default)
        {
            if (!TryParseEnum<HostEnums.ScopeStatus>(status, out var parsed))
                return InvalidEnum<OdmNxBindingView>("binding status", status);
            return MapSingle(await _bindings.ChangeStatusAsync(id, parsed, ct), MapBinding);
        }

        public async Task<OldShare.Result<OdmNxBindingView>> SetBindingRequirementAsync(
            OdmNxSetBindingRequirementRequest request,
            CancellationToken ct = default)
        {
            if (request is null)
                return InvalidRequest<OdmNxBindingView>("SetBindingRequirement request is required.");
            if (!TryParseEnum<HostEnums.RequirementMissingPolicy>(request.MissingPolicy, out var policy))
                return InvalidEnum<OdmNxBindingView>("missing policy", request.MissingPolicy);
            if (!TryParseSourcePrecedence(request.SourcePrecedence, out var precedence))
                return OldShare.Result<OdmNxBindingView>.Fail(
                    "Unsupported sourcePrecedence value.",
                    HostContracts.HostErrorCodes.InvalidRequest);

            var result = await _bindings.SetRequirementAsync(
                new HostContracts.SetBindingRequirementCommand(
                    request.BindingId,
                    request.ParamName,
                    request.IsRequired,
                    policy,
                    request.DefaultValue,
                    request.SourcePreference,
                    request.IsSealed,
                    precedence,
                    request.IsEligibleAsCondition),
                ct);
            return MapSingle(result, MapBinding);
        }

        public async Task<OldShare.Result<OdmNxBindingView>> RemoveBindingRequirementAsync(
            Guid bindingId,
            string paramName,
            CancellationToken ct = default)
            => MapSingle(await _bindings.RemoveRequirementAsync(bindingId, paramName, ct), MapBinding);

        // ===== RequirementPolicy =====

        public async Task<OldShare.Result<IReadOnlyList<OdmNxRequirementPolicyView>>> ListRequirementPoliciesAsync(
            string scopeType,
            string? scopeKey,
            CancellationToken ct = default)
        {
            if (!TryParseEnum<HostEnums.RuleSetScopeType>(scopeType, out var parsed))
                return InvalidEnum<IReadOnlyList<OdmNxRequirementPolicyView>>("scope type", scopeType);

            var result = await _requirementPolicies.ListByScopeAsync(parsed, scopeKey, ct);
            if (result.IsFailure)
                return ToOldFailure<IReadOnlyList<OdmNxRequirementPolicyView>>(result.Error!);
            return OldShare.Result<IReadOnlyList<OdmNxRequirementPolicyView>>.Ok(
                result.Value!.Select(MapRequirementPolicy).ToArray());
        }

        public async Task<OldShare.Result<OdmNxRequirementPolicyView>> GetRequirementPolicyAsync(
            Guid id,
            CancellationToken ct = default)
            => MapSingle(await _requirementPolicies.GetAsync(id, ct), MapRequirementPolicy);

        public async Task<OldShare.Result<OdmNxRequirementPolicyView>> CreateRequirementPolicyAsync(
            OdmNxCreateRequirementPolicyRequest request,
            CancellationToken ct = default)
        {
            if (request is null)
                return InvalidRequest<OdmNxRequirementPolicyView>("CreateRequirementPolicy request is required.");
            if (!TryParseEnum<HostEnums.RuleSetScopeType>(request.ScopeType, out var scopeType))
                return InvalidEnum<OdmNxRequirementPolicyView>("scope type", request.ScopeType);

            var result = await _requirementPolicies.CreateAsync(
                new HostContracts.CreateRequirementPolicyCommand(
                    request.PolicyKey,
                    scopeType,
                    request.ScopeKey,
                    request.RuleSetPublicationId,
                    request.IsEnabled),
                ct);
            return MapSingle(result, MapRequirementPolicy);
        }

        public async Task<OldShare.Result<OdmNxRequirementPolicyView>> UpdateRequirementPolicyAsync(
            OdmNxUpdateRequirementPolicyRequest request,
            CancellationToken ct = default)
        {
            if (request is null)
                return InvalidRequest<OdmNxRequirementPolicyView>("UpdateRequirementPolicy request is required.");

            var result = await _requirementPolicies.UpdateAsync(
                new HostContracts.UpdateRequirementPolicyCommand(
                    request.Id,
                    request.RuleSetPublicationId,
                    request.IsEnabled),
                ct);
            return MapSingle(result, MapRequirementPolicy);
        }

        public async Task<OldShare.Result<OdmNxRequirementPolicyView>> ChangeRequirementPolicyStatusAsync(
            Guid id,
            string status,
            CancellationToken ct = default)
        {
            if (!TryParseEnum<HostEnums.ScopeStatus>(status, out var parsed))
                return InvalidEnum<OdmNxRequirementPolicyView>("policy status", status);
            return MapSingle(await _requirementPolicies.ChangeStatusAsync(id, parsed, ct), MapRequirementPolicy);
        }

        // ===== ApplicabilityPolicy =====

        public async Task<OldShare.Result<IReadOnlyList<OdmNxApplicabilityPolicyView>>> ListApplicabilityPoliciesAsync(
            string scopeType,
            string? scopeKey,
            CancellationToken ct = default)
        {
            if (!TryParseEnum<HostEnums.RuleSetScopeType>(scopeType, out var parsed))
                return InvalidEnum<IReadOnlyList<OdmNxApplicabilityPolicyView>>("scope type", scopeType);

            var result = await _applicabilityPolicies.ListByScopeAsync(parsed, scopeKey, ct);
            if (result.IsFailure)
                return ToOldFailure<IReadOnlyList<OdmNxApplicabilityPolicyView>>(result.Error!);
            return OldShare.Result<IReadOnlyList<OdmNxApplicabilityPolicyView>>.Ok(
                result.Value!.Select(MapApplicabilityPolicy).ToArray());
        }

        public async Task<OldShare.Result<OdmNxApplicabilityPolicyView>> GetApplicabilityPolicyAsync(
            Guid id,
            CancellationToken ct = default)
            => MapSingle(await _applicabilityPolicies.GetAsync(id, ct), MapApplicabilityPolicy);

        public async Task<OldShare.Result<OdmNxApplicabilityPolicyView>> CreateApplicabilityPolicyAsync(
            OdmNxCreateApplicabilityPolicyRequest request,
            CancellationToken ct = default)
        {
            if (request is null)
                return InvalidRequest<OdmNxApplicabilityPolicyView>("CreateApplicabilityPolicy request is required.");
            if (!TryParseEnum<HostEnums.RuleSetScopeType>(request.ScopeType, out var scopeType))
                return InvalidEnum<OdmNxApplicabilityPolicyView>("scope type", request.ScopeType);
            if (!TryParseEnum<HostEnums.ApplicabilityTargetType>(request.TargetType, out var targetType))
                return InvalidEnum<OdmNxApplicabilityPolicyView>("target type", request.TargetType);
            if (!TryParseEnum<HostEnums.ApplicabilityOutcome>(request.Outcome, out var outcome))
                return InvalidEnum<OdmNxApplicabilityPolicyView>("applicability outcome", request.Outcome);

            var result = await _applicabilityPolicies.CreateAsync(
                new HostContracts.CreateApplicabilityPolicyCommand(
                    request.PolicyKey,
                    scopeType,
                    request.ScopeKey,
                    targetType,
                    request.TargetKey,
                    request.ConditionJson,
                    outcome,
                    request.ReasonCode,
                    request.ReasonText,
                    request.Version),
                ct);
            return MapSingle(result, MapApplicabilityPolicy);
        }

        public async Task<OldShare.Result<OdmNxApplicabilityPolicyView>> UpdateApplicabilityPolicyAsync(
            OdmNxUpdateApplicabilityPolicyRequest request,
            CancellationToken ct = default)
        {
            if (request is null)
                return InvalidRequest<OdmNxApplicabilityPolicyView>("UpdateApplicabilityPolicy request is required.");
            if (!TryParseEnum<HostEnums.ApplicabilityTargetType>(request.TargetType, out var targetType))
                return InvalidEnum<OdmNxApplicabilityPolicyView>("target type", request.TargetType);
            if (!TryParseEnum<HostEnums.ApplicabilityOutcome>(request.Outcome, out var outcome))
                return InvalidEnum<OdmNxApplicabilityPolicyView>("applicability outcome", request.Outcome);

            var result = await _applicabilityPolicies.UpdateAsync(
                new HostContracts.UpdateApplicabilityPolicyCommand(
                    request.Id,
                    targetType,
                    request.TargetKey,
                    request.ConditionJson,
                    outcome,
                    request.ReasonCode,
                    request.ReasonText),
                ct);
            return MapSingle(result, MapApplicabilityPolicy);
        }

        public async Task<OldShare.Result<OdmNxApplicabilityPolicyView>> ChangeApplicabilityPolicyStatusAsync(
            Guid id,
            string status,
            CancellationToken ct = default)
        {
            if (!TryParseEnum<HostEnums.ScopeStatus>(status, out var parsed))
                return InvalidEnum<OdmNxApplicabilityPolicyView>("policy status", status);
            return MapSingle(await _applicabilityPolicies.ChangeStatusAsync(id, parsed, ct), MapApplicabilityPolicy);
        }

        // ===== Mapping / helpers =====

        private static OldShare.Result<TView> MapSingle<THost, TView>(
            HostContracts.Result<THost> hostResult,
            Func<THost, TView> mapper)
        {
            if (hostResult.IsFailure)
                return ToOldFailure<TView>(hostResult.Error!);
            return OldShare.Result<TView>.Ok(mapper(hostResult.Value!));
        }

        private static OldShare.Result<T> ToOldFailure<T>(HostContracts.ApplicationError error)
            => OldShare.Result<T>.Fail(error.Message, error.Code, error.Details);

        private static OldShare.Result<T> InvalidRequest<T>(string message)
            => OldShare.Result<T>.Fail(message, HostContracts.HostErrorCodes.InvalidRequest);

        private static OldShare.Result<T> InvalidEnum<T>(string field, string? value)
            => OldShare.Result<T>.Fail(
                $"Unsupported {field} '{value}'.",
                HostContracts.HostErrorCodes.InvalidRequest);

        private static IReadOnlyList<HostContracts.CapabilityBindingDto>? ToHostCapabilityBindings(
            IReadOnlyList<OdmNxCapabilityBindingInput>? bindings)
            => bindings?.Select(item => new HostContracts.CapabilityBindingDto(
                item.Capability,
                item.ProviderReference)).ToArray();

        private static OdmNxBindingView MapBinding(HostContracts.TestItemStandardBindingDto dto)
            => new(
                dto.Id,
                dto.TestItemId,
                dto.StandardId,
                dto.StandardFamilyId,
                dto.SupplementRuleSetRef,
                dto.ProducerPreference,
                dto.Priority,
                dto.Status.ToString(),
                dto.EffectiveDateUtc,
                dto.ExtraParameterRequirements.Select(MapRequirement).ToArray(),
                dto.CapabilityBindings.Select(item => new OdmNxCapabilityBindingView(
                    item.Capability,
                    item.ProviderReference)).ToArray(),
                dto.CreatedAtUtc,
                dto.UpdatedAtUtc);

        private static OdmNxTestItemRequirementView MapRequirement(HostContracts.TestItemParameterRequirementDto dto)
            => new(
                dto.ParamName,
                dto.IsRequired,
                dto.MissingPolicy.ToString(),
                dto.DefaultValue,
                dto.SourcePreference,
                dto.IsSealed,
                dto.SourcePrecedence.Select(item => item.ToString()).ToArray(),
                dto.IsEligibleAsCondition);

        private static OdmNxRequirementPolicyView MapRequirementPolicy(HostContracts.RequirementPolicyDto dto)
            => new(
                dto.Id,
                dto.PolicyKey,
                dto.ScopeType.ToString(),
                dto.ScopeKey,
                dto.RuleSetPublicationId,
                dto.IsEnabled,
                dto.Status.ToString(),
                dto.CreatedAtUtc,
                dto.UpdatedAtUtc);

        private static OdmNxApplicabilityPolicyView MapApplicabilityPolicy(HostContracts.ApplicabilityPolicyDto dto)
            => new(
                dto.Id,
                dto.PolicyKey,
                dto.ScopeType.ToString(),
                dto.ScopeKey,
                dto.TargetType.ToString(),
                dto.TargetKey,
                dto.ConditionJson,
                dto.Outcome.ToString(),
                dto.ReasonCode,
                dto.ReasonText,
                dto.Version,
                dto.Status.ToString(),
                dto.CreatedAtUtc,
                dto.UpdatedAtUtc);

        private static bool TryParseEnum<TEnum>(string? raw, out TEnum value)
            where TEnum : struct, Enum
        {
            value = default;
            if (string.IsNullOrWhiteSpace(raw))
                return false;
            return Enum.TryParse(raw.Trim(), true, out value) && Enum.IsDefined(value);
        }

        private static bool TryParseSourcePrecedence(
            IReadOnlyList<string>? raw,
            out IReadOnlyList<HostEnums.ParameterSourceKind>? parsed)
        {
            parsed = null;
            if (raw is null || raw.Count == 0)
                return true;

            var list = new List<HostEnums.ParameterSourceKind>();
            foreach (var item in raw)
            {
                if (!TryParseEnum<HostEnums.ParameterSourceKind>(item, out var value))
                    return false;
                list.Add(value);
            }

            parsed = list;
            return true;
        }
    }
}
