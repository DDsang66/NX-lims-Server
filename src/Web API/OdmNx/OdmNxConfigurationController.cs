using Microsoft.AspNetCore.Mvc;
using NX_lims_Softlines_Command_System.src.Application.Contract.DTOs.OdmNxConfiguration;
using NX_lims_Softlines_Command_System.src.Application.Interface;
using NX_lims_Softlines_Command_System.src.Domain.Share;

namespace NX_lims_Softlines_Command_System.src.Web_API.OdmNx
{
    /// <summary>
    /// 旧 Web 外层 Shell 的 Host 原生配置 API（供前端配置页面使用）。
    /// 所有请求只通过旧侧端口进入 Host Application，不直接暴露 Host Domain/Infrastructure。
    /// </summary>
    [ApiController]
    [Route("api/odm-nx/config")]
    public sealed class OdmNxConfigurationController : ControllerBase
    {
        private readonly IOdmNxCatalogConfigPort _catalog;
        private readonly IOdmNxRuleConfigPort _rules;

        public OdmNxConfigurationController(
            IOdmNxCatalogConfigPort catalog,
            IOdmNxRuleConfigPort rules)
        {
            _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
            _rules = rules ?? throw new ArgumentNullException(nameof(rules));
        }

        // ===== ParamDefinition =====

        [HttpGet("param-definitions")]
        public Task<Result<IReadOnlyList<OdmNxParamDefinitionView>>> ListParamDefinitionsAsync(CancellationToken ct)
            => _catalog.ListParamDefinitionsAsync(ct);

        [HttpGet("param-definitions/{paramName}")]
        public Task<Result<OdmNxParamDefinitionView>> GetParamDefinitionAsync(
            string paramName,
            CancellationToken ct)
            => _catalog.GetParamDefinitionAsync(paramName, ct);

        [HttpPost("param-definitions")]
        public Task<Result<OdmNxParamDefinitionView>> CreateParamDefinitionAsync(
            [FromBody] OdmNxCreateParamDefinitionRequest request,
            CancellationToken ct)
            => _catalog.CreateParamDefinitionAsync(request, ct);

        [HttpPut("param-definitions/{paramName}")]
        public Task<Result<OdmNxParamDefinitionView>> UpdateParamDefinitionAsync(
            string paramName,
            [FromBody] OdmNxUpdateParamDefinitionRequest request,
            CancellationToken ct)
            => _catalog.UpdateParamDefinitionAsync(paramName, request, ct);

        [HttpPost("param-definitions/{paramName}/activate")]
        public Task<Result<OdmNxParamDefinitionView>> ActivateParamDefinitionAsync(
            string paramName,
            CancellationToken ct)
            => _catalog.ActivateParamDefinitionAsync(paramName, ct);

        [HttpPost("param-definitions/{paramName}/deprecate")]
        public Task<Result<OdmNxParamDefinitionView>> DeprecateParamDefinitionAsync(
            string paramName,
            CancellationToken ct)
            => _catalog.DeprecateParamDefinitionAsync(paramName, ct);

        // ===== TestItem =====

        [HttpGet("test-items")]
        public Task<Result<IReadOnlyList<OdmNxTestItemView>>> ListTestItemsAsync(CancellationToken ct)
            => _catalog.ListTestItemsAsync(ct);

        [HttpGet("test-items/{testItemId}")]
        public Task<Result<OdmNxTestItemView>> GetTestItemAsync(string testItemId, CancellationToken ct)
            => _catalog.GetTestItemAsync(testItemId, ct);

        [HttpPost("test-items")]
        public Task<Result<OdmNxTestItemView>> CreateTestItemAsync(
            [FromBody] OdmNxCreateTestItemRequest request,
            CancellationToken ct)
            => _catalog.CreateTestItemAsync(request, ct);

        [HttpPut("test-items/{testItemId}")]
        public Task<Result<OdmNxTestItemView>> UpdateTestItemAsync(
            string testItemId,
            [FromBody] OdmNxUpdateTestItemRequest request,
            CancellationToken ct)
            => _catalog.UpdateTestItemAsync(request with { TestItemId = testItemId }, ct);

        [HttpPost("test-items/{testItemId}/status")]
        public Task<Result<OdmNxTestItemView>> ChangeTestItemStatusAsync(
            string testItemId,
            [FromQuery] string status,
            CancellationToken ct)
            => _catalog.ChangeTestItemStatusAsync(testItemId, status, ct);

        [HttpPost("test-items/{testItemId}/requirement-groups")]
        public Task<Result<OdmNxTestItemView>> AddRequirementGroupAsync(
            string testItemId,
            [FromBody] OdmNxAddRequirementGroupRequest request,
            CancellationToken ct)
            => _catalog.AddRequirementGroupAsync(request with { TestItemId = testItemId }, ct);

        [HttpPut("test-items/{testItemId}/requirement-groups/{groupKey}")]
        public Task<Result<OdmNxTestItemView>> UpdateRequirementGroupAsync(
            string testItemId,
            string groupKey,
            [FromBody] OdmNxUpdateRequirementGroupRequest request,
            CancellationToken ct)
            => _catalog.UpdateRequirementGroupAsync(
                request with { TestItemId = testItemId, GroupKey = groupKey },
                ct);

        [HttpPost("test-items/{testItemId}/requirements")]
        public Task<Result<OdmNxTestItemView>> SetTestItemRequirementAsync(
            string testItemId,
            [FromBody] OdmNxSetTestItemRequirementRequest request,
            CancellationToken ct)
            => _catalog.SetTestItemRequirementAsync(request with { TestItemId = testItemId }, ct);

        // ===== StandardFamily =====

        [HttpGet("standard-families")]
        public Task<Result<IReadOnlyList<OdmNxStandardFamilyView>>> ListStandardFamiliesAsync(CancellationToken ct)
            => _catalog.ListStandardFamiliesAsync(ct);

        [HttpGet("standard-families/{familyId}")]
        public Task<Result<OdmNxStandardFamilyView>> GetStandardFamilyAsync(string familyId, CancellationToken ct)
            => _catalog.GetStandardFamilyAsync(familyId, ct);

        [HttpPost("standard-families")]
        public Task<Result<OdmNxStandardFamilyView>> CreateStandardFamilyAsync(
            [FromBody] OdmNxCreateStandardFamilyRequest request,
            CancellationToken ct)
            => _catalog.CreateStandardFamilyAsync(request, ct);

        [HttpPut("standard-families/{familyId}")]
        public Task<Result<OdmNxStandardFamilyView>> UpdateStandardFamilyAsync(
            string familyId,
            [FromBody] OdmNxUpdateStandardFamilyRequest request,
            CancellationToken ct)
            => _catalog.UpdateStandardFamilyAsync(request with { StandardFamilyId = familyId }, ct);

        [HttpPost("standard-families/{familyId}/status")]
        public Task<Result<OdmNxStandardFamilyView>> ChangeStandardFamilyStatusAsync(
            string familyId,
            [FromQuery] string status,
            CancellationToken ct)
            => _catalog.ChangeStandardFamilyStatusAsync(familyId, status, ct);

        [HttpPost("standard-families/{familyId}/contributions")]
        public Task<Result<OdmNxStandardFamilyView>> SetStandardFamilyContributionAsync(
            string familyId,
            [FromBody] OdmNxSetStandardFamilyContributionRequest request,
            CancellationToken ct)
            => _catalog.SetStandardFamilyContributionAsync(request with { StandardFamilyId = familyId }, ct);

        // ===== Standard =====

        [HttpGet("standards")]
        public Task<Result<IReadOnlyList<OdmNxStandardView>>> ListStandardsAsync(CancellationToken ct)
            => _catalog.ListStandardsAsync(ct);

        [HttpGet("standards/{standardId}")]
        public Task<Result<OdmNxStandardView>> GetStandardAsync(string standardId, CancellationToken ct)
            => _catalog.GetStandardAsync(standardId, ct);

        [HttpPost("standards")]
        public Task<Result<OdmNxStandardView>> CreateStandardAsync(
            [FromBody] OdmNxCreateStandardRequest request,
            CancellationToken ct)
            => _catalog.CreateStandardAsync(request, ct);

        [HttpPut("standards/{standardId}")]
        public Task<Result<OdmNxStandardView>> UpdateStandardAsync(
            string standardId,
            [FromBody] OdmNxUpdateStandardRequest request,
            CancellationToken ct)
            => _catalog.UpdateStandardAsync(request with { StandardId = standardId }, ct);

        [HttpPost("standards/{standardId}/status")]
        public Task<Result<OdmNxStandardView>> ChangeStandardStatusAsync(
            string standardId,
            [FromQuery] string status,
            CancellationToken ct)
            => _catalog.ChangeStandardStatusAsync(standardId, status, ct);

        [HttpPost("standards/{standardId}/contributions")]
        public Task<Result<OdmNxStandardView>> SetStandardContributionAsync(
            string standardId,
            [FromBody] OdmNxSetStandardContributionRequest request,
            CancellationToken ct)
            => _catalog.SetStandardContributionAsync(request with { StandardId = standardId }, ct);

        // ===== Buyer =====

        [HttpGet("buyers")]
        public Task<Result<IReadOnlyList<OdmNxBuyerView>>> ListBuyersAsync(CancellationToken ct)
            => _catalog.ListBuyersAsync(ct);

        [HttpGet("buyers/{buyerId}")]
        public Task<Result<OdmNxBuyerView>> GetBuyerAsync(string buyerId, CancellationToken ct)
            => _catalog.GetBuyerAsync(buyerId, ct);

        [HttpPost("buyers")]
        public Task<Result<OdmNxBuyerView>> CreateBuyerAsync(
            [FromBody] OdmNxCreateBuyerRequest request,
            CancellationToken ct)
            => _catalog.CreateBuyerAsync(request, ct);

        [HttpPut("buyers/{buyerId}")]
        public Task<Result<OdmNxBuyerView>> UpdateBuyerAsync(
            string buyerId,
            [FromBody] OdmNxUpdateBuyerRequest request,
            CancellationToken ct)
            => _catalog.UpdateBuyerAsync(request with { BuyerId = buyerId }, ct);

        [HttpPost("buyers/{buyerId}/status")]
        public Task<Result<OdmNxBuyerView>> ChangeBuyerStatusAsync(
            string buyerId,
            [FromQuery] string status,
            CancellationToken ct)
            => _catalog.ChangeBuyerStatusAsync(buyerId, status, ct);

        [HttpPost("buyers/{buyerId}/packages")]
        public Task<Result<OdmNxBuyerView>> AddBuyerPackageAsync(
            string buyerId,
            [FromBody] OdmNxAddBuyerPackageRequest request,
            CancellationToken ct)
            => _catalog.AddBuyerPackageAsync(request with { BuyerId = buyerId }, ct);

        [HttpPut("buyers/{buyerId}/packages/{packageId}")]
        public Task<Result<OdmNxBuyerView>> UpdateBuyerPackageAsync(
            string buyerId,
            string packageId,
            [FromBody] OdmNxUpdateBuyerPackageRequest request,
            CancellationToken ct)
            => _catalog.UpdateBuyerPackageAsync(
                request with { BuyerId = buyerId, PackageId = packageId },
                ct);

        [HttpPost("buyers/{buyerId}/packages/{packageId}/lines")]
        public Task<Result<OdmNxBuyerView>> AddPackageLineAsync(
            string buyerId,
            string packageId,
            [FromBody] OdmNxAddPackageLineRequest request,
            CancellationToken ct)
            => _catalog.AddPackageLineAsync(
                request with { BuyerId = buyerId, PackageId = packageId },
                ct);

        [HttpPut("buyers/{buyerId}/packages/{packageId}/lines/{lineId}")]
        public Task<Result<OdmNxBuyerView>> UpdatePackageLineAsync(
            string buyerId,
            string packageId,
            string lineId,
            [FromBody] OdmNxUpdatePackageLineRequest request,
            CancellationToken ct)
            => _catalog.UpdatePackageLineAsync(
                request with { BuyerId = buyerId, PackageId = packageId, LineId = lineId },
                ct);

        [HttpPost("buyers/{buyerId}/manual-policies")]
        public Task<Result<OdmNxBuyerView>> AddBuyerManualPolicyAsync(
            string buyerId,
            [FromBody] OdmNxAddBuyerManualPolicyRequest request,
            CancellationToken ct)
            => _catalog.AddBuyerManualPolicyAsync(request with { BuyerId = buyerId }, ct);

        [HttpPut("buyers/{buyerId}/manual-policies/{policyKey}")]
        public Task<Result<OdmNxBuyerView>> UpdateBuyerManualPolicyAsync(
            string buyerId,
            string policyKey,
            [FromBody] OdmNxUpdateBuyerManualPolicyRequest request,
            CancellationToken ct)
            => _catalog.UpdateBuyerManualPolicyAsync(
                request with { BuyerId = buyerId, PolicyKey = policyKey },
                ct);

        // ===== Rule Authoring / Publication =====

        [HttpPost("rule-sets/preview")]
        public Task<Result<OdmNxRulePreviewView>> PreviewRuleAsync(
            [FromBody] OdmNxRulePreviewRequest request,
            CancellationToken ct)
            => _rules.PreviewAsync(request, ct);

        [HttpGet("rule-sets")]
        public Task<Result<IReadOnlyList<OdmNxRulePublicationView>>> ListPublicationsAsync(
            [FromQuery] string? scopeType,
            [FromQuery] string? scopeKey,
            [FromQuery] string? status,
            CancellationToken ct)
            => _rules.ListPublicationsAsync(scopeType, scopeKey, status, ct);

        [HttpPost("rule-sets/drafts")]
        public Task<Result<OdmNxRuleDraftView>> CreateRuleDraftAsync(
            [FromBody] OdmNxCreateRuleDraftRequest request,
            CancellationToken ct)
            => _rules.CreateDraftAsync(request, ct);

        [HttpPut("rule-sets/{publicationId:guid}/source")]
        public Task<Result<OdmNxRuleDraftView>> UpdateRuleSourceAsync(
            Guid publicationId,
            [FromBody] OdmNxUpdateRuleDraftRequest request,
            CancellationToken ct)
            => _rules.UpdateSourceAsync(request with { PublicationId = publicationId }, ct);

        [HttpGet("rule-sets/{publicationId:guid}/edit")]
        public Task<Result<OdmNxRuleEditView>> GetRuleForEditAsync(Guid publicationId, CancellationToken ct)
            => _rules.GetForEditAsync(publicationId, ct);

        [HttpGet("rule-sets/{publicationId:guid}")]
        public Task<Result<OdmNxRulePublicationView>> GetPublicationAsync(Guid publicationId, CancellationToken ct)
            => _rules.GetPublicationAsync(publicationId, ct);

        [HttpPost("rule-sets/{publicationId:guid}/publish")]
        public Task<Result<OdmNxRulePublicationView>> PublishRuleAsync(
            Guid publicationId,
            [FromQuery] string? actor,
            CancellationToken ct)
            => _rules.PublishAsync(publicationId, ResolveActor(actor), ct);

        [HttpPost("rule-sets/{publicationId:guid}/activate")]
        public Task<Result<OdmNxRulePublicationView>> ActivateRuleAsync(
            Guid publicationId,
            [FromQuery] string? actor,
            CancellationToken ct)
            => _rules.ActivateAsync(publicationId, ResolveActor(actor), ct);

        /// <summary>操作者解析：显式 actor 优先，其次 JWT name、X-Actor 请求头；都无则保持 null。</summary>
        private string? ResolveActor(string? actor)
        {
            if (!string.IsNullOrWhiteSpace(actor))
                return actor.Trim();
            var claimName = User?.FindFirst("name")?.Value
                            ?? User?.FindFirst(System.Security.Claims.ClaimTypes.Name)?.Value;
            if (!string.IsNullOrWhiteSpace(claimName))
                return claimName.Trim();
            var header = Request.Headers["X-Actor"].FirstOrDefault();
            return string.IsNullOrWhiteSpace(header) ? null : header.Trim();
        }

        [HttpPost("rule-sets/{publicationId:guid}/archive")]
        public Task<Result<OdmNxRulePublicationView>> ArchiveRuleAsync(Guid publicationId, CancellationToken ct)
            => _rules.ArchiveAsync(publicationId, ct);

        // ===== Unified Condition Compilation =====

        /// <summary>把条件 DSL 或条件 AST JSON 编译为 ConditionNode 规范 JSON（供需求组激活条件、适用性策略条件共用）。</summary>
        [HttpPost("conditions/compile")]
        public Task<Result<OdmNxConditionCompileView>> CompileConditionAsync(
            [FromBody] OdmNxConditionCompileRequest request,
            CancellationToken ct)
            => _rules.CompileConditionAsync(request, ct);

        // ===== ProcedureProfile =====

        [HttpGet("procedure-profiles")]
        public Task<Result<IReadOnlyList<OdmNxProcedureProfileView>>> ListProcedureProfilesAsync(CancellationToken ct)
            => _catalog.ListProcedureProfilesAsync(ct);

        [HttpGet("procedure-profiles/{profileId}")]
        public Task<Result<OdmNxProcedureProfileView>> GetProcedureProfileAsync(string profileId, CancellationToken ct)
            => _catalog.GetProcedureProfileAsync(profileId, ct);

        [HttpPost("procedure-profiles")]
        public Task<Result<OdmNxProcedureProfileView>> CreateProcedureProfileAsync(
            [FromBody] OdmNxCreateProcedureProfileRequest request,
            CancellationToken ct)
            => _catalog.CreateProcedureProfileAsync(request, ct);

        [HttpPut("procedure-profiles/{profileId}")]
        public Task<Result<OdmNxProcedureProfileView>> UpdateProcedureProfileAsync(
            string profileId,
            [FromBody] OdmNxUpdateProcedureProfileRequest request,
            CancellationToken ct)
            => _catalog.UpdateProcedureProfileAsync(request with { ProcedureProfileId = profileId }, ct);

        [HttpPost("procedure-profiles/{profileId}/status")]
        public Task<Result<OdmNxProcedureProfileView>> ChangeProcedureProfileStatusAsync(
            string profileId,
            [FromQuery] string status,
            CancellationToken ct)
            => _catalog.ChangeProcedureProfileStatusAsync(profileId, status, ct);

        [HttpPost("procedure-profiles/{profileId}/contributions")]
        public Task<Result<OdmNxProcedureProfileView>> SetProcedureProfileContributionAsync(
            string profileId,
            [FromBody] OdmNxSetProcedureProfileContributionRequest request,
            CancellationToken ct)
            => _catalog.SetProcedureProfileContributionAsync(request with { ProcedureProfileId = profileId }, ct);


        // ===== Paged Search =====

        [HttpGet("param-definitions/search")]
        public Task<Result<OdmNxPagedResult<OdmNxParamDefinitionView>>> SearchParamDefinitionsAsync(
            [FromQuery] string? keyword = null,
            [FromQuery] string? status = null,
            [FromQuery] int page = 1,
            [FromQuery] int pageSize = 20,
            CancellationToken ct = default)
            => _catalog.SearchParamDefinitionsAsync(
                new OdmNxCatalogSearchQuery(keyword, status, page, pageSize),
                ct);

        [HttpGet("test-items/search")]
        public Task<Result<OdmNxPagedResult<OdmNxTestItemView>>> SearchTestItemsAsync(
            [FromQuery] string? keyword = null,
            [FromQuery] string? status = null,
            [FromQuery] int page = 1,
            [FromQuery] int pageSize = 20,
            CancellationToken ct = default)
            => _catalog.SearchTestItemsAsync(
                new OdmNxCatalogSearchQuery(keyword, status, page, pageSize),
                ct);

        [HttpGet("standard-families/search")]
        public Task<Result<OdmNxPagedResult<OdmNxStandardFamilyView>>> SearchStandardFamiliesAsync(
            [FromQuery] string? keyword = null,
            [FromQuery] string? status = null,
            [FromQuery] int page = 1,
            [FromQuery] int pageSize = 20,
            CancellationToken ct = default)
            => _catalog.SearchStandardFamiliesAsync(
                new OdmNxCatalogSearchQuery(keyword, status, page, pageSize),
                ct);

        [HttpGet("standards/search")]
        public Task<Result<OdmNxPagedResult<OdmNxStandardView>>> SearchStandardsAsync(
            [FromQuery] string? keyword = null,
            [FromQuery] string? status = null,
            [FromQuery] int page = 1,
            [FromQuery] int pageSize = 20,
            CancellationToken ct = default)
            => _catalog.SearchStandardsAsync(
                new OdmNxCatalogSearchQuery(keyword, status, page, pageSize),
                ct);

        [HttpGet("buyers/search")]
        public Task<Result<OdmNxPagedResult<OdmNxBuyerView>>> SearchBuyersAsync(
            [FromQuery] string? keyword = null,
            [FromQuery] string? status = null,
            [FromQuery] int page = 1,
            [FromQuery] int pageSize = 20,
            CancellationToken ct = default)
            => _catalog.SearchBuyersAsync(
                new OdmNxCatalogSearchQuery(keyword, status, page, pageSize),
                ct);

        [HttpGet("procedure-profiles/search")]
        public Task<Result<OdmNxPagedResult<OdmNxProcedureProfileView>>> SearchProcedureProfilesAsync(
            [FromQuery] string? keyword = null,
            [FromQuery] string? status = null,
            [FromQuery] int page = 1,
            [FromQuery] int pageSize = 20,
            CancellationToken ct = default)
            => _catalog.SearchProcedureProfilesAsync(
                new OdmNxCatalogSearchQuery(keyword, status, page, pageSize),
                ct);

        [HttpGet("rule-sets/search")]
        public Task<Result<OdmNxPagedResult<OdmNxRulePublicationView>>> SearchRuleSetsAsync(
            [FromQuery] string? keyword = null,
            [FromQuery] string? scopeType = null,
            [FromQuery] string? scopeKey = null,
            [FromQuery] string? status = null,
            [FromQuery] int page = 1,
            [FromQuery] int pageSize = 20,
            CancellationToken ct = default)
            => _rules.SearchPublicationsAsync(
                new OdmNxPublicationSearchQuery(keyword, scopeType, scopeKey, status, page, pageSize),
                ct);

        // ===== Dropdown Candidates =====

        [HttpGet("candidates/param-definitions")]
        public Task<Result<IReadOnlyList<OdmNxParamDefinitionView>>> ListActiveParamDefinitionsAsync(
            [FromQuery] string? keyword = null,
            CancellationToken ct = default)
            => _catalog.ListActiveParamDefinitionsAsync(keyword, ct);

        [HttpGet("candidates/test-items")]
        public Task<Result<IReadOnlyList<OdmNxTestItemView>>> ListActiveTestItemsAsync(
            [FromQuery] string? keyword = null,
            CancellationToken ct = default)
            => _catalog.ListActiveTestItemsAsync(keyword, ct);

        [HttpGet("candidates/standard-families")]
        public Task<Result<IReadOnlyList<OdmNxStandardFamilyView>>> ListActiveStandardFamiliesAsync(
            [FromQuery] string? keyword = null,
            CancellationToken ct = default)
            => _catalog.ListActiveStandardFamiliesAsync(keyword, ct);

        [HttpGet("candidates/standards")]
        public Task<Result<IReadOnlyList<OdmNxStandardView>>> ListActiveStandardsAsync(
            [FromQuery] string? keyword = null,
            CancellationToken ct = default)
            => _catalog.ListActiveStandardsAsync(keyword, ct);

        [HttpGet("candidates/buyers")]
        public Task<Result<IReadOnlyList<OdmNxBuyerView>>> ListActiveBuyersAsync(
            [FromQuery] string? keyword = null,
            CancellationToken ct = default)
            => _catalog.ListActiveBuyersAsync(keyword, ct);

        [HttpGet("candidates/procedure-profiles")]
        public Task<Result<IReadOnlyList<OdmNxProcedureProfileView>>> ListActiveProcedureProfilesAsync(
            [FromQuery] string? keyword = null,
            CancellationToken ct = default)
            => _catalog.ListActiveProcedureProfilesAsync(keyword, ct);

        [HttpGet("candidates/rule-sets")]
        public Task<Result<IReadOnlyList<OdmNxRulePublicationView>>> ListCandidateRuleSetsAsync(
            [FromQuery] string? scopeType = null,
            [FromQuery] string? scopeKey = null,
            [FromQuery] string? keyword = null,
            CancellationToken ct = default)
            => _rules.ListCandidatePublicationsAsync(scopeType, scopeKey, keyword, ct);

        // ===== Removals =====

        [HttpDelete("procedure-profiles/{profileId}/contributions/{paramName}")]
        public Task<Result<OdmNxProcedureProfileView>> RemoveProcedureProfileContributionAsync(
            string profileId,
            string paramName,
            CancellationToken ct)
            => _catalog.RemoveProcedureProfileContributionAsync(profileId, paramName, ct);

        [HttpDelete("test-items/{testItemId}/requirement-groups/{groupKey}")]
        public Task<Result<OdmNxTestItemView>> RemoveRequirementGroupAsync(
            string testItemId,
            string groupKey,
            CancellationToken ct)
            => _catalog.RemoveRequirementGroupAsync(testItemId, groupKey, ct);

        [HttpDelete("test-items/{testItemId}/requirement-groups/{groupKey}/requirements/{paramName}")]
        public Task<Result<OdmNxTestItemView>> RemoveTestItemRequirementAsync(
            string testItemId,
            string groupKey,
            string paramName,
            CancellationToken ct)
            => _catalog.RemoveTestItemRequirementAsync(testItemId, groupKey, paramName, ct);

        [HttpDelete("standard-families/{familyId}/contributions/{paramName}")]
        public Task<Result<OdmNxStandardFamilyView>> RemoveStandardFamilyContributionAsync(
            string familyId,
            string paramName,
            CancellationToken ct)
            => _catalog.RemoveStandardFamilyContributionAsync(familyId, paramName, ct);

        [HttpDelete("standards/{standardId}/contributions/{paramName}")]
        public Task<Result<OdmNxStandardView>> RemoveStandardContributionAsync(
            string standardId,
            string paramName,
            CancellationToken ct)
            => _catalog.RemoveStandardContributionAsync(standardId, paramName, ct);

        [HttpDelete("buyers/{buyerId}/packages/{packageId}")]
        public Task<Result<OdmNxBuyerView>> RemoveBuyerPackageAsync(
            string buyerId,
            string packageId,
            CancellationToken ct)
            => _catalog.RemoveBuyerPackageAsync(buyerId, packageId, ct);

        [HttpDelete("buyers/{buyerId}/packages/{packageId}/lines/{lineId}")]
        public Task<Result<OdmNxBuyerView>> RemovePackageLineAsync(
            string buyerId,
            string packageId,
            string lineId,
            CancellationToken ct)
            => _catalog.RemovePackageLineAsync(buyerId, packageId, lineId, ct);

        [HttpDelete("buyers/{buyerId}/manual-policies/{policyKey}")]
        public Task<Result<OdmNxBuyerView>> RemoveBuyerManualPolicyAsync(
            string buyerId,
            string policyKey,
            CancellationToken ct)
            => _catalog.RemoveBuyerManualPolicyAsync(buyerId, policyKey, ct);

    }
}
