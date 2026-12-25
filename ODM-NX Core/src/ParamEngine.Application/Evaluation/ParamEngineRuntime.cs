using OdmNx.ParamEngine.Application.Contracts;
using OdmNx.ParamEngine.Core.Abstractions;
using OdmNx.ParamEngine.Core.Evaluation;
using OdmNx.ParamEngine.Core.Expressions;
using OdmNx.ParamEngine.Core.Ports;
using OdmNx.ParamEngine.Core.Validation;

namespace OdmNx.ParamEngine.Application.Evaluation;

/// <summary>
/// Reference orchestration for rule-set evaluation.
/// Later phases replace linear scans with compiled rule plans and indexing while preserving these semantics.
/// </summary>
public sealed class ParamEngineRuntime : IParamEngineRuntime
{
    private readonly IParamRuleSetProvider _ruleSetProvider;
    private readonly IConditionEvaluator _conditionEvaluator;
    private readonly IParamEngineTelemetry _telemetry;
    private readonly RuleSetValidator _validator;

    /// <summary>
    /// 注入规则集提供者、条件求值器、可选遥测端口与可选规则集校验器；
    /// 未提供遥测时使用空实现，未提供校验器时使用默认深度/节点限制的静态校验器。
    /// </summary>
    public ParamEngineRuntime(
        IParamRuleSetProvider ruleSetProvider,
        IConditionEvaluator conditionEvaluator,
        IParamEngineTelemetry? telemetry = null,
        RuleSetValidator? validator = null)
    {
        _ruleSetProvider = ruleSetProvider ?? throw new ArgumentNullException(nameof(ruleSetProvider));
        _conditionEvaluator = conditionEvaluator ?? throw new ArgumentNullException(nameof(conditionEvaluator));
        _telemetry = telemetry ?? NullParamEngineTelemetry.Instance;
        _validator = validator ?? RuleSetValidator.Default;
    }

    /// <summary>
    /// 加载规则集快照并校验其静态结构，校验失败时抛出 <see cref="RuleSetValidationException"/>；
    /// 校验通过后按优先级执行规则，返回参数结果和每条规则的 Trace；
    /// 单条规则异常会被记录并跳过，`StopOnMatch` 命中后停止后续规则。
    /// </summary>
    public async Task<ParamEvaluationResult> EvaluateAsync(
        ParamEvaluationRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var snapshot = await _ruleSetProvider.GetAsync(request.RuleSetVersion, cancellationToken)
            ?? throw new RuleSetNotFoundException(request.RuleSetVersion);

        var validation = _validator.Validate(snapshot);
        if (!validation.IsValid)
            throw new RuleSetValidationException(validation);

        var context = new ConditionContext(request.Conditions);
        var parameters = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        var traces = new List<RuleMatchTrace>();
        var collectTraces = request.TraceLevel != EvaluationTraceLevel.None;

        foreach (var rule in snapshot.Rules
                     .Where(rule => rule.IsActive)
                     .OrderBy(rule => rule.Priority)
                     .ThenBy(rule => rule.RuleId, StringComparer.Ordinal))
        {
            cancellationToken.ThrowIfCancellationRequested();

            var primaryParam = rule.Actions.Count > 0
                ? rule.Actions[0].TargetParameter
                : string.Empty;

            try
            {
                var truth = _conditionEvaluator.Evaluate(rule.Condition, context);
                var matched = truth == TruthValue.True;
                _telemetry.RuleEvaluated(rule.RuleId, matched);

                if (!matched)
                {
                    if (collectTraces)
                    {
                        traces.Add(new RuleMatchTrace
                        {
                            RuleId = rule.RuleId,
                            ParamName = primaryParam,
                            Priority = rule.Priority,
                            ConditionResult = truth,
                            Matched = false,
                            ReasonCode = truth == TruthValue.Unknown
                                ? RuleMatchReasonCodes.Unknown
                                : RuleMatchReasonCodes.NotMatched,
                            Reason = truth == TruthValue.Unknown
                                ? "Condition evaluated to Unknown (missing or unconvertible data)."
                                : "Condition did not match."
                        });
                    }

                    continue;
                }

                var (assigned, warnings) = ApplyActions(rule, context, parameters);
                if (collectTraces)
                {
                    traces.Add(new RuleMatchTrace
                    {
                        RuleId = rule.RuleId,
                        ParamName = primaryParam,
                        Priority = rule.Priority,
                        ConditionResult = truth,
                        Matched = true,
                        AssignedParameters = assigned,
                        Warnings = warnings,
                        ReasonCode = RuleMatchReasonCodes.Matched,
                        Reason = "Condition matched."
                    });
                }

                if (rule.StopOnMatch)
                    break;
            }
            catch (Exception ex)
            {
                _telemetry.RuleFailed(rule.RuleId, ex);
                if (collectTraces)
                {
                    traces.Add(new RuleMatchTrace
                    {
                        RuleId = rule.RuleId,
                        ParamName = primaryParam,
                        Priority = rule.Priority,
                        ConditionResult = TruthValue.Unknown,
                        Matched = false,
                        ReasonCode = RuleMatchReasonCodes.RuleExecutionFailed,
                        Reason = $"Rule execution failed: {ex.Message}"
                    });
                }
            }
        }

        return new ParamEvaluationResult
        {
            RuleSetVersion = snapshot.Version,
            Parameters = parameters,
            RuleTraces = traces
        };
    }

    /// <summary>
    /// 按顺序执行规则命中后的赋值动作：成功解析即写入；缺失时尝试 DefaultValue；必填缺失记录警告。
    /// 已写入的参数通过派生上下文对同一规则内后续动作可见，但不会回流到后续规则的条件上下文。
    /// </summary>
    private (IReadOnlyList<string> Assigned, IReadOnlyList<string> Warnings) ApplyActions(
        RuleDefinition rule,
        ConditionContext context,
        Dictionary<string, object?> parameters)
    {
        var assigned = new List<string>();
        var warnings = new List<string>();
        var actionContext = context;

        foreach (var action in rule.Actions)
        {
            if (string.IsNullOrWhiteSpace(action.TargetParameter))
            {
                warnings.Add("Action has an empty target parameter and was skipped.");
                continue;
            }

            var evaluated = _conditionEvaluator.EvaluateValue(action.Value, actionContext);

            object? value;
            if (evaluated.IsResolved)
            {
                value = ValueCoercion.Normalize(evaluated.Value);
            }
            else if (action.DefaultValue is not null)
            {
                value = ValueCoercion.Normalize(action.DefaultValue);
            }
            else
            {
                if (action.IsRequired)
                {
                    warnings.Add(
                        $"Required assignment to '{action.TargetParameter}' was skipped: {evaluated.Error}");
                }

                continue;
            }

            parameters[action.TargetParameter] = value;
            actionContext = actionContext.WithValue(action.TargetParameter, value);
            assigned.Add(action.TargetParameter);
        }

        return (assigned, warnings);
    }
}
