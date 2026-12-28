using OdmNx.Host.Application.Interfaces;
using OdmNx.Host.Application.Services;
using OdmNx.Host.Domain.Aggregates.Publications;
using OdmNx.Host.Domain.Enums;
using OdmNx.ParamEngine.Core.Evaluation;
using OdmNx.ParamEngine.Core.Ports;

namespace OdmNx.Host.Infrastructure.Providers;

/// <summary>
/// 作用域化规则集 provider：实现 Core <see cref="IParamRuleSetProvider"/>，
/// 按发布快照 Reference 或 Active(Global) 从新库读取 RuleSetPublication 并反序列化为 RuleSetSnapshot。
/// 仅 Published/Active 快照可用于计算；Draft/Archived 返回 null。
/// </summary>
public sealed class ScopedRuleSetProvider : IParamRuleSetProvider
{
    private readonly IRuleSetPublicationRepository _repository;

    /// <summary>注入规则集发布仓储。</summary>
    public ScopedRuleSetProvider(IRuleSetPublicationRepository repository)
    {
        _repository = repository ?? throw new ArgumentNullException(nameof(repository));
    }

    /// <summary>
    /// 按版本引用解析规则集快照：
    /// <paramref name="version"/> 为空时取 Global 作用域当前 Active 快照；否则按 Reference 精确查找。
    /// </summary>
    public async Task<RuleSetSnapshot?> GetAsync(string? version, CancellationToken cancellationToken = default)
    {
        RuleSetPublication? publication;
        if (string.IsNullOrWhiteSpace(version))
        {
            publication = await _repository.GetActiveAsync(
                RuleSetScopeType.Global,
                string.Empty,
                cancellationToken);
        }
        else
        {
            publication = await _repository.GetByReferenceAsync(version.Trim(), cancellationToken);
        }

        if (publication is null)
            return null;

        if (publication.Status is not (RuleSetPublicationStatus.Published or RuleSetPublicationStatus.Active))
            return null;

        return CoreRuleSetJson.DeserializeRuleSet(publication.RuleSetJson);
    }
}
