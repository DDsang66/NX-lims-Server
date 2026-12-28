using OdmNx.Host.Application.Contracts;
using OdmNx.Host.Domain.Aggregates.Authoring;

namespace OdmNx.Host.Application.Interfaces;

/// <summary>规则集可编辑源文档仓储端口。</summary>
public interface IRuleSetAuthoringDocumentRepository : IRepository<RuleSetAuthoringDocument, Guid>
{
    /// <summary>按规则集发布 Id 读取对应的可编辑源文档。</summary>
    Task<RuleSetAuthoringDocument?> GetByPublicationIdAsync(
        Guid publicationId,
        CancellationToken cancellationToken = default);
}

/// <summary>规则编写应用服务端口：编译草稿、源文档回显/更新、预览。</summary>
public interface IRuleAuthoringApplicationService
{
    /// <summary>编译编写源并创建 RuleSetPublication 草稿 + 源文档。</summary>
    Task<Result<RuleAuthoringDraftDto>> CreateDraftAsync(
        CreateRuleAuthoringDraftCommand command,
        CancellationToken cancellationToken = default);

    /// <summary>重新编译并更新草稿内容与源文档（仅 Draft 可更新）。</summary>
    Task<Result<RuleAuthoringDraftDto>> UpdateSourceAsync(
        UpdateRuleAuthoringSourceCommand command,
        CancellationToken cancellationToken = default);

    /// <summary>读取草稿可编辑源（用于回显编辑）。</summary>
    Task<Result<RuleAuthoringEditDto>> GetForEditAsync(
        Guid publicationId,
        CancellationToken cancellationToken = default);

    /// <summary>编译并 Dry-run 预览；不落库。</summary>
    Task<Result<RuleAuthoringPreviewDto>> PreviewAsync(
        PreviewRuleAuthoringCommand command,
        CancellationToken cancellationToken = default);
}
