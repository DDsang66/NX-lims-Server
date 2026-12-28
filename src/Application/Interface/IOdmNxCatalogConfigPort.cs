using NX_lims_Softlines_Command_System.src.Application.Contract.DTOs.OdmNxConfiguration;
using NX_lims_Softlines_Command_System.src.Domain.Share;

namespace NX_lims_Softlines_Command_System.src.Application.Interface
{
    /// <summary>
    /// 旧 Web 外层 Shell 的 Host 配置目录端口：参数定义、测试项、标准/标准族、买家/套餐。
    /// 旧业务只依赖本端口与旧侧 DTO，不感知 Host 类型。
    /// </summary>
    public interface IOdmNxCatalogConfigPort
    {
        Task<Result<OdmNxParamDefinitionView>> CreateParamDefinitionAsync(
            OdmNxCreateParamDefinitionRequest request,
            CancellationToken ct = default);

        Task<Result<OdmNxParamDefinitionView>> UpdateParamDefinitionAsync(
            string paramName,
            OdmNxUpdateParamDefinitionRequest request,
            CancellationToken ct = default);

        Task<Result<OdmNxParamDefinitionView>> ActivateParamDefinitionAsync(string paramName, CancellationToken ct = default);

        Task<Result<OdmNxParamDefinitionView>> DeprecateParamDefinitionAsync(string paramName, CancellationToken ct = default);

        Task<Result<OdmNxParamDefinitionView>> GetParamDefinitionAsync(string paramName, CancellationToken ct = default);

        Task<Result<OdmNxTestItemView>> CreateTestItemAsync(
            OdmNxCreateTestItemRequest request,
            CancellationToken ct = default);

        Task<Result<OdmNxTestItemView>> UpdateTestItemAsync(
            OdmNxUpdateTestItemRequest request,
            CancellationToken ct = default);

        Task<Result<OdmNxTestItemView>> ChangeTestItemStatusAsync(
            string testItemId,
            string status,
            CancellationToken ct = default);

        Task<Result<OdmNxTestItemView>> AddRequirementGroupAsync(
            OdmNxAddRequirementGroupRequest request,
            CancellationToken ct = default);

        Task<Result<OdmNxTestItemView>> UpdateRequirementGroupAsync(
            OdmNxUpdateRequirementGroupRequest request,
            CancellationToken ct = default);

        Task<Result<OdmNxTestItemView>> SetTestItemRequirementAsync(
            OdmNxSetTestItemRequirementRequest request,
            CancellationToken ct = default);

        Task<Result<OdmNxTestItemView>> GetTestItemAsync(string testItemId, CancellationToken ct = default);

        Task<Result<OdmNxStandardFamilyView>> CreateStandardFamilyAsync(
            OdmNxCreateStandardFamilyRequest request,
            CancellationToken ct = default);

        Task<Result<OdmNxStandardFamilyView>> UpdateStandardFamilyAsync(
            OdmNxUpdateStandardFamilyRequest request,
            CancellationToken ct = default);

        Task<Result<OdmNxStandardFamilyView>> ChangeStandardFamilyStatusAsync(
            string familyId,
            string status,
            CancellationToken ct = default);

        Task<Result<OdmNxStandardFamilyView>> SetStandardFamilyContributionAsync(
            OdmNxSetStandardFamilyContributionRequest request,
            CancellationToken ct = default);

        Task<Result<OdmNxStandardFamilyView>> GetStandardFamilyAsync(string familyId, CancellationToken ct = default);

        Task<Result<OdmNxStandardView>> CreateStandardAsync(
            OdmNxCreateStandardRequest request,
            CancellationToken ct = default);

        Task<Result<OdmNxStandardView>> UpdateStandardAsync(
            OdmNxUpdateStandardRequest request,
            CancellationToken ct = default);

        Task<Result<OdmNxStandardView>> ChangeStandardStatusAsync(
            string standardId,
            string status,
            CancellationToken ct = default);

        Task<Result<OdmNxStandardView>> SetStandardContributionAsync(
            OdmNxSetStandardContributionRequest request,
            CancellationToken ct = default);

        Task<Result<OdmNxStandardView>> GetStandardAsync(string standardId, CancellationToken ct = default);

        Task<Result<OdmNxBuyerView>> CreateBuyerAsync(
            OdmNxCreateBuyerRequest request,
            CancellationToken ct = default);

        Task<Result<OdmNxBuyerView>> UpdateBuyerAsync(
            OdmNxUpdateBuyerRequest request,
            CancellationToken ct = default);

        Task<Result<OdmNxBuyerView>> ChangeBuyerStatusAsync(
            string buyerId,
            string status,
            CancellationToken ct = default);

        Task<Result<OdmNxBuyerView>> AddBuyerPackageAsync(
            OdmNxAddBuyerPackageRequest request,
            CancellationToken ct = default);

        Task<Result<OdmNxBuyerView>> UpdateBuyerPackageAsync(
            OdmNxUpdateBuyerPackageRequest request,
            CancellationToken ct = default);

        Task<Result<OdmNxBuyerView>> AddPackageLineAsync(
            OdmNxAddPackageLineRequest request,
            CancellationToken ct = default);

        Task<Result<OdmNxBuyerView>> UpdatePackageLineAsync(
            OdmNxUpdatePackageLineRequest request,
            CancellationToken ct = default);

        Task<Result<OdmNxBuyerView>> AddBuyerManualPolicyAsync(
            OdmNxAddBuyerManualPolicyRequest request,
            CancellationToken ct = default);

        Task<Result<OdmNxBuyerView>> UpdateBuyerManualPolicyAsync(
            OdmNxUpdateBuyerManualPolicyRequest request,
            CancellationToken ct = default);

        Task<Result<OdmNxBuyerView>> GetBuyerAsync(string buyerId, CancellationToken ct = default);

        Task<Result<IReadOnlyList<OdmNxParamDefinitionView>>> ListParamDefinitionsAsync(CancellationToken ct = default);

        Task<Result<IReadOnlyList<OdmNxTestItemView>>> ListTestItemsAsync(CancellationToken ct = default);

        Task<Result<IReadOnlyList<OdmNxStandardFamilyView>>> ListStandardFamiliesAsync(CancellationToken ct = default);

        Task<Result<IReadOnlyList<OdmNxStandardView>>> ListStandardsAsync(CancellationToken ct = default);

        Task<Result<IReadOnlyList<OdmNxBuyerView>>> ListBuyersAsync(CancellationToken ct = default);

        Task<Result<IReadOnlyList<OdmNxProcedureProfileView>>> ListProcedureProfilesAsync(CancellationToken ct = default);

        Task<Result<OdmNxProcedureProfileView>> GetProcedureProfileAsync(string profileId, CancellationToken ct = default);

        Task<Result<OdmNxProcedureProfileView>> CreateProcedureProfileAsync(
            OdmNxCreateProcedureProfileRequest request,
            CancellationToken ct = default);

        Task<Result<OdmNxProcedureProfileView>> UpdateProcedureProfileAsync(
            OdmNxUpdateProcedureProfileRequest request,
            CancellationToken ct = default);

        Task<Result<OdmNxProcedureProfileView>> ChangeProcedureProfileStatusAsync(
            string profileId,
            string status,
            CancellationToken ct = default);

        Task<Result<OdmNxProcedureProfileView>> SetProcedureProfileContributionAsync(
            OdmNxSetProcedureProfileContributionRequest request,
            CancellationToken ct = default);

        Task<Result<OdmNxProcedureProfileView>> RemoveProcedureProfileContributionAsync(
            string profileId,
            string paramName,
            CancellationToken ct = default);

        Task<Result<OdmNxTestItemView>> RemoveRequirementGroupAsync(
            string testItemId,
            string groupKey,
            CancellationToken ct = default);

        Task<Result<OdmNxTestItemView>> RemoveTestItemRequirementAsync(
            string testItemId,
            string groupKey,
            string paramName,
            CancellationToken ct = default);

        Task<Result<OdmNxStandardFamilyView>> RemoveStandardFamilyContributionAsync(
            string familyId,
            string paramName,
            CancellationToken ct = default);

        Task<Result<OdmNxStandardView>> RemoveStandardContributionAsync(
            string standardId,
            string paramName,
            CancellationToken ct = default);

        Task<Result<OdmNxBuyerView>> RemoveBuyerPackageAsync(
            string buyerId,
            string packageId,
            CancellationToken ct = default);

        Task<Result<OdmNxBuyerView>> RemovePackageLineAsync(
            string buyerId,
            string packageId,
            string lineId,
            CancellationToken ct = default);

        Task<Result<OdmNxBuyerView>> RemoveBuyerManualPolicyAsync(
            string buyerId,
            string policyKey,
            CancellationToken ct = default);

        Task<Result<OdmNxPagedResult<OdmNxParamDefinitionView>>> SearchParamDefinitionsAsync(
            OdmNxCatalogSearchQuery query,
            CancellationToken ct = default);

        Task<Result<OdmNxPagedResult<OdmNxTestItemView>>> SearchTestItemsAsync(
            OdmNxCatalogSearchQuery query,
            CancellationToken ct = default);

        Task<Result<OdmNxPagedResult<OdmNxStandardFamilyView>>> SearchStandardFamiliesAsync(
            OdmNxCatalogSearchQuery query,
            CancellationToken ct = default);

        Task<Result<OdmNxPagedResult<OdmNxStandardView>>> SearchStandardsAsync(
            OdmNxCatalogSearchQuery query,
            CancellationToken ct = default);

        Task<Result<OdmNxPagedResult<OdmNxBuyerView>>> SearchBuyersAsync(
            OdmNxCatalogSearchQuery query,
            CancellationToken ct = default);

        Task<Result<OdmNxPagedResult<OdmNxProcedureProfileView>>> SearchProcedureProfilesAsync(
            OdmNxCatalogSearchQuery query,
            CancellationToken ct = default);

        Task<Result<IReadOnlyList<OdmNxParamDefinitionView>>> ListActiveParamDefinitionsAsync(
            string? keyword = null,
            CancellationToken ct = default);

        Task<Result<IReadOnlyList<OdmNxTestItemView>>> ListActiveTestItemsAsync(
            string? keyword = null,
            CancellationToken ct = default);

        Task<Result<IReadOnlyList<OdmNxStandardFamilyView>>> ListActiveStandardFamiliesAsync(
            string? keyword = null,
            CancellationToken ct = default);

        Task<Result<IReadOnlyList<OdmNxStandardView>>> ListActiveStandardsAsync(
            string? keyword = null,
            CancellationToken ct = default);

        Task<Result<IReadOnlyList<OdmNxBuyerView>>> ListActiveBuyersAsync(
            string? keyword = null,
            CancellationToken ct = default);

        Task<Result<IReadOnlyList<OdmNxProcedureProfileView>>> ListActiveProcedureProfilesAsync(
            string? keyword = null,
            CancellationToken ct = default);
    }
}
