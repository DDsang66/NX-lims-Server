using OdmNx.Host.Application.Interfaces;
using OdmNx.Host.Application.Services;
using OdmNx.Host.Domain.Aggregates.Publications;
using OdmNx.Host.Domain.Enums;
using OdmNx.ParamEngine.Core.Evaluation;
using OdmNx.ParamEngine.Core.Ports;

namespace OdmNx.Host.Infrastructure.Providers;

/// <summary>
/// 回放专用规则集 provider：按精确 Reference 读取并允许 Published / Active / Archived 快照，
/// 用于确定性回放；正常求值仍由 <see cref="ScopedRuleSetProvider"/> 仅允许 Published / Active。
/// </summary>
public sealed class ReplayScopedRuleSetProvider : IParamRuleSetProvider
{
    private readonly IRuleSetPublicationRepository _repository;

    /// <summary>注入规则集发布仓储。</summary>
    public ReplayScopedRuleSetProvider(IRuleSetPublicationRepository repository)
    {
        _repository = repository ?? throw new ArgumentNullException(nameof(repository));
    }

    /// <inheritdoc />
    public async Task<RuleSetSnapshot?> GetAsync(string? version, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(version))
            return null;

        var publication = await _repository.GetByReferenceAsync(version.Trim(), cancellationToken);
        if (publication is null)
            return null;

        if (publication.Status is not (RuleSetPublicationStatus.Published
            or RuleSetPublicationStatus.Active
            or RuleSetPublicationStatus.Archived))
        {
            return null;
        }

        return CoreRuleSetJson.DeserializeRuleSet(publication.RuleSetJson);
    }
}
