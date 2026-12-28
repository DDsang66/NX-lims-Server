using Microsoft.AspNetCore.Mvc;
using NX_lims_Softlines_Command_System.src.Application.Contract.DTOs.OdmNxConfiguration;
using NX_lims_Softlines_Command_System.src.Application.Interface;
using NX_lims_Softlines_Command_System.src.Domain.Share;

namespace NX_lims_Softlines_Command_System.src.Web_API.OdmNx
{
    /// <summary>
    /// 旧 Web 外层 Shell 的绑定/需求策略/适用性策略配置 API。
    /// </summary>
    [ApiController]
    [Route("api/odm-nx/config")]
    public sealed class OdmNxPolicyConfigurationController : ControllerBase
    {
        private readonly IOdmNxPolicyConfigPort _policies;

        public OdmNxPolicyConfigurationController(IOdmNxPolicyConfigPort policies)
        {
            _policies = policies ?? throw new ArgumentNullException(nameof(policies));
        }

        // ===== Bindings =====

        [HttpGet("bindings")]
        public Task<Result<IReadOnlyList<OdmNxBindingView>>> ListBindingsAsync(
            [FromQuery] string testItemId,
            CancellationToken ct)
            => _policies.ListBindingsByTestItemAsync(testItemId, ct);

        [HttpGet("bindings/{id:guid}")]
        public Task<Result<OdmNxBindingView>> GetBindingAsync(Guid id, CancellationToken ct)
            => _policies.GetBindingAsync(id, ct);

        [HttpPost("bindings")]
        public Task<Result<OdmNxBindingView>> CreateBindingAsync(
            [FromBody] OdmNxCreateBindingRequest request,
            CancellationToken ct)
            => _policies.CreateBindingAsync(request, ct);

        [HttpPut("bindings/{id:guid}")]
        public Task<Result<OdmNxBindingView>> UpdateBindingAsync(
            Guid id,
            [FromBody] OdmNxUpdateBindingRequest request,
            CancellationToken ct)
            => _policies.UpdateBindingAsync(request with { Id = id }, ct);

        [HttpPost("bindings/{id:guid}/status")]
        public Task<Result<OdmNxBindingView>> ChangeBindingStatusAsync(
            Guid id,
            [FromQuery] string status,
            CancellationToken ct)
            => _policies.ChangeBindingStatusAsync(id, status, ct);

        [HttpPost("bindings/{id:guid}/requirements")]
        public Task<Result<OdmNxBindingView>> SetBindingRequirementAsync(
            Guid id,
            [FromBody] OdmNxSetBindingRequirementRequest request,
            CancellationToken ct)
            => _policies.SetBindingRequirementAsync(request with { BindingId = id }, ct);

        [HttpDelete("bindings/{id:guid}/requirements/{paramName}")]
        public Task<Result<OdmNxBindingView>> RemoveBindingRequirementAsync(
            Guid id,
            string paramName,
            CancellationToken ct)
            => _policies.RemoveBindingRequirementAsync(id, paramName, ct);

        // ===== RequirementPolicy =====

        [HttpGet("requirement-policies")]
        public Task<Result<IReadOnlyList<OdmNxRequirementPolicyView>>> ListRequirementPoliciesAsync(
            [FromQuery] string scopeType,
            [FromQuery] string? scopeKey,
            CancellationToken ct)
            => _policies.ListRequirementPoliciesAsync(scopeType, scopeKey, ct);

        [HttpGet("requirement-policies/{id:guid}")]
        public Task<Result<OdmNxRequirementPolicyView>> GetRequirementPolicyAsync(Guid id, CancellationToken ct)
            => _policies.GetRequirementPolicyAsync(id, ct);

        [HttpPost("requirement-policies")]
        public Task<Result<OdmNxRequirementPolicyView>> CreateRequirementPolicyAsync(
            [FromBody] OdmNxCreateRequirementPolicyRequest request,
            CancellationToken ct)
            => _policies.CreateRequirementPolicyAsync(request, ct);

        [HttpPut("requirement-policies/{id:guid}")]
        public Task<Result<OdmNxRequirementPolicyView>> UpdateRequirementPolicyAsync(
            Guid id,
            [FromBody] OdmNxUpdateRequirementPolicyRequest request,
            CancellationToken ct)
            => _policies.UpdateRequirementPolicyAsync(request with { Id = id }, ct);

        [HttpPost("requirement-policies/{id:guid}/status")]
        public Task<Result<OdmNxRequirementPolicyView>> ChangeRequirementPolicyStatusAsync(
            Guid id,
            [FromQuery] string status,
            CancellationToken ct)
            => _policies.ChangeRequirementPolicyStatusAsync(id, status, ct);

        // ===== ApplicabilityPolicy =====

        [HttpGet("applicability-policies")]
        public Task<Result<IReadOnlyList<OdmNxApplicabilityPolicyView>>> ListApplicabilityPoliciesAsync(
            [FromQuery] string scopeType,
            [FromQuery] string? scopeKey,
            CancellationToken ct)
            => _policies.ListApplicabilityPoliciesAsync(scopeType, scopeKey, ct);

        [HttpGet("applicability-policies/{id:guid}")]
        public Task<Result<OdmNxApplicabilityPolicyView>> GetApplicabilityPolicyAsync(Guid id, CancellationToken ct)
            => _policies.GetApplicabilityPolicyAsync(id, ct);

        [HttpPost("applicability-policies")]
        public Task<Result<OdmNxApplicabilityPolicyView>> CreateApplicabilityPolicyAsync(
            [FromBody] OdmNxCreateApplicabilityPolicyRequest request,
            CancellationToken ct)
            => _policies.CreateApplicabilityPolicyAsync(request, ct);

        [HttpPut("applicability-policies/{id:guid}")]
        public Task<Result<OdmNxApplicabilityPolicyView>> UpdateApplicabilityPolicyAsync(
            Guid id,
            [FromBody] OdmNxUpdateApplicabilityPolicyRequest request,
            CancellationToken ct)
            => _policies.UpdateApplicabilityPolicyAsync(request with { Id = id }, ct);

        [HttpPost("applicability-policies/{id:guid}/status")]
        public Task<Result<OdmNxApplicabilityPolicyView>> ChangeApplicabilityPolicyStatusAsync(
            Guid id,
            [FromQuery] string status,
            CancellationToken ct)
            => _policies.ChangeApplicabilityPolicyStatusAsync(id, status, ct);
    }
}
