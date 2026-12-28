using NX_lims_Softlines_Command_System.src.Application.Contract.DTOs.OdmNxConfiguration;
using NX_lims_Softlines_Command_System.src.Domain.Share;

namespace NX_lims_Softlines_Command_System.src.Application.Interface
{
    /// <summary>
    /// 旧 Web 外层 Shell 的 Host 绑定与策略配置端口：
    /// TestItemStandardBinding / RequirementPolicy / ApplicabilityPolicy。
    /// </summary>
    public interface IOdmNxPolicyConfigPort
    {
        Task<Result<IReadOnlyList<OdmNxBindingView>>> ListBindingsByTestItemAsync(
            string testItemId,
            CancellationToken ct = default);

        Task<Result<OdmNxBindingView>> GetBindingAsync(Guid id, CancellationToken ct = default);

        Task<Result<OdmNxBindingView>> CreateBindingAsync(
            OdmNxCreateBindingRequest request,
            CancellationToken ct = default);

        Task<Result<OdmNxBindingView>> UpdateBindingAsync(
            OdmNxUpdateBindingRequest request,
            CancellationToken ct = default);

        Task<Result<OdmNxBindingView>> ChangeBindingStatusAsync(
            Guid id,
            string status,
            CancellationToken ct = default);

        Task<Result<OdmNxBindingView>> SetBindingRequirementAsync(
            OdmNxSetBindingRequirementRequest request,
            CancellationToken ct = default);

        Task<Result<OdmNxBindingView>> RemoveBindingRequirementAsync(
            Guid bindingId,
            string paramName,
            CancellationToken ct = default);

        Task<Result<IReadOnlyList<OdmNxRequirementPolicyView>>> ListRequirementPoliciesAsync(
            string scopeType,
            string? scopeKey,
            CancellationToken ct = default);

        Task<Result<OdmNxRequirementPolicyView>> GetRequirementPolicyAsync(Guid id, CancellationToken ct = default);

        Task<Result<OdmNxRequirementPolicyView>> CreateRequirementPolicyAsync(
            OdmNxCreateRequirementPolicyRequest request,
            CancellationToken ct = default);

        Task<Result<OdmNxRequirementPolicyView>> UpdateRequirementPolicyAsync(
            OdmNxUpdateRequirementPolicyRequest request,
            CancellationToken ct = default);

        Task<Result<OdmNxRequirementPolicyView>> ChangeRequirementPolicyStatusAsync(
            Guid id,
            string status,
            CancellationToken ct = default);

        Task<Result<IReadOnlyList<OdmNxApplicabilityPolicyView>>> ListApplicabilityPoliciesAsync(
            string scopeType,
            string? scopeKey,
            CancellationToken ct = default);

        Task<Result<OdmNxApplicabilityPolicyView>> GetApplicabilityPolicyAsync(Guid id, CancellationToken ct = default);

        Task<Result<OdmNxApplicabilityPolicyView>> CreateApplicabilityPolicyAsync(
            OdmNxCreateApplicabilityPolicyRequest request,
            CancellationToken ct = default);

        Task<Result<OdmNxApplicabilityPolicyView>> UpdateApplicabilityPolicyAsync(
            OdmNxUpdateApplicabilityPolicyRequest request,
            CancellationToken ct = default);

        Task<Result<OdmNxApplicabilityPolicyView>> ChangeApplicabilityPolicyStatusAsync(
            Guid id,
            string status,
            CancellationToken ct = default);
    }
}
