using OdmNx.Host.Application.Interfaces;
using OdmNx.ParamEngine.Application.Evaluation;
using OdmNx.ParamEngine.Core.Evaluation;
using OdmNx.ParamEngine.Core.Expressions;

namespace OdmNx.Host.Infrastructure.Providers;

/// <summary>确定性回放运行时：使用允许 Archived 精确引用的规则集 provider 执行 Core 规则集。</summary>
public sealed class ReplayEvaluationRuntime : IEvaluationReplayRuntime
{
    private readonly ParamEngineRuntime _runtime;

    /// <summary>注入发布仓储与 Core 条件求值器。</summary>
    public ReplayEvaluationRuntime(
        IRuleSetPublicationRepository publications,
        IConditionEvaluator conditionEvaluator)
    {
        ArgumentNullException.ThrowIfNull(publications);
        ArgumentNullException.ThrowIfNull(conditionEvaluator);
        _runtime = new ParamEngineRuntime(
            new ReplayScopedRuleSetProvider(publications),
            conditionEvaluator);
    }

    /// <inheritdoc />
    public Task<ParamEvaluationResult> EvaluateAsync(
        ParamEvaluationRequest request,
        CancellationToken cancellationToken = default)
        => _runtime.EvaluateAsync(request, cancellationToken);
}
