using OdmNx.ParamEngine.Core.Evaluation;

namespace OdmNx.ParamEngine.Core.Ports;

/// <summary>
/// Loads a published rule-set snapshot. Implementations live in Infrastructure or in the host adapter.
/// </summary>
public interface IParamRuleSetProvider
{
    /// <summary>
    /// 按版本加载规则集快照；version 为 null 时返回当前启用版本，找不到返回 null。
    /// </summary>
    Task<RuleSetSnapshot?> GetAsync(string? version, CancellationToken cancellationToken = default);
}
