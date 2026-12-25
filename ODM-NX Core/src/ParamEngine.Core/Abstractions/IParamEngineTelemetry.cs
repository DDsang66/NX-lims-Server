namespace OdmNx.ParamEngine.Core.Abstractions;

/// <summary>
/// Observability port. Core code never depends on Microsoft.Extensions.Logging directly.
/// </summary>
public interface IParamEngineTelemetry
{
    /// <summary>
    /// 记录一次规则条件评估结果（是否命中）。
    /// </summary>
    void RuleEvaluated(string ruleId, bool matched);

    /// <summary>
    /// 记录规则执行过程中抛出的异常，便于宿主接入日志或指标系统。
    /// </summary>
    void RuleFailed(string ruleId, Exception exception);
}

public sealed class NullParamEngineTelemetry : IParamEngineTelemetry
{
    public static NullParamEngineTelemetry Instance { get; } = new();

    /// <summary>
    /// 私有构造，仅通过 <see cref="Instance"/> 提供空遥测单例。
    /// </summary>
    private NullParamEngineTelemetry()
    {
    }

    /// <summary>
    /// 空实现：不记录规则评估事件。
    /// </summary>
    public void RuleEvaluated(string ruleId, bool matched)
    {
    }

    /// <summary>
    /// 空实现：不记录规则执行异常。
    /// </summary>
    public void RuleFailed(string ruleId, Exception exception)
    {
    }
}
