using NX_lims_Softlines_Command_System.src.Application.Contract.DTOs.OdmNxConfiguration;
using NX_lims_Softlines_Command_System.src.Domain.Share;

namespace NX_lims_Softlines_Command_System.src.Application.Interface
{
    /// <summary>
    /// 旧 Web 外层 Shell 的 Host 规则配置端口：
    /// 通过 Host Authoring 原生 DSL / 规范 JSON / 结构化 DTO 编写、预览、发布、激活规则集。
    /// 不接收旧 ConditionPattern。
    /// </summary>
    public interface IOdmNxRuleConfigPort
    {
        Task<Result<OdmNxRulePreviewView>> PreviewAsync(
            OdmNxRulePreviewRequest request,
            CancellationToken ct = default);

        Task<Result<OdmNxRuleDraftView>> CreateDraftAsync(
            OdmNxCreateRuleDraftRequest request,
            CancellationToken ct = default);

        Task<Result<OdmNxRuleDraftView>> UpdateSourceAsync(
            OdmNxUpdateRuleDraftRequest request,
            CancellationToken ct = default);

        Task<Result<OdmNxRuleEditView>> GetForEditAsync(Guid publicationId, CancellationToken ct = default);

        Task<Result<OdmNxRulePublicationView>> GetPublicationAsync(Guid publicationId, CancellationToken ct = default);

        Task<Result<OdmNxRulePublicationView>> PublishAsync(
            Guid publicationId,
            string? actor = null,
            CancellationToken ct = default);

        Task<Result<OdmNxRulePublicationView>> ActivateAsync(
            Guid publicationId,
            string? actor = null,
            CancellationToken ct = default);

        Task<Result<OdmNxRulePublicationView>> ArchiveAsync(Guid publicationId, CancellationToken ct = default);

        Task<Result<IReadOnlyList<OdmNxRulePublicationView>>> ListPublicationsAsync(
            string? scopeType = null,
            string? scopeKey = null,
            string? status = null,
            CancellationToken ct = default);

        /// <summary>统一条件编译入口：DSL/条件 AST JSON → ConditionNode 规范 JSON + 可读描述 + 诊断。</summary>
        Task<Result<OdmNxConditionCompileView>> CompileConditionAsync(
            OdmNxConditionCompileRequest request,
            CancellationToken ct = default);

        Task<Result<OdmNxPagedResult<OdmNxRulePublicationView>>> SearchPublicationsAsync(
            OdmNxPublicationSearchQuery query,
            CancellationToken ct = default);

        Task<Result<IReadOnlyList<OdmNxRulePublicationView>>> ListCandidatePublicationsAsync(
            string? scopeType = null,
            string? scopeKey = null,
            string? keyword = null,
            CancellationToken ct = default);
    }
}
