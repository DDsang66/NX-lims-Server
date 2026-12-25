namespace OdmNx.ParamEngine.Core.Evaluation;

public enum EvaluationValueState
{
    Resolved = 0,
    Missing = 1,
    Failed = 2,
    Unknown = 3
}

/// <summary>
/// Result of evaluating a <c>ValueExpression</c>. Missing means the field/operand does not exist;
/// Failed means the expression was malformed or a function/type conversion failed;
/// Unknown means evaluation depended on a condition that evaluated to Unknown (for example IfExpression).
/// Literal null is Resolved with Value = null.
/// </summary>
public sealed record EvaluationValue
{
    public EvaluationValueState State { get; init; }

    public object? Value { get; init; }

    public string? Error { get; init; }

    public bool IsResolved => State == EvaluationValueState.Resolved;

    /// <summary>
    /// 构造“已成功解析”的结果；值可以为 null（字面量 null 也属于成功解析）。
    /// </summary>
    public static EvaluationValue Ok(object? value) => new()
    {
        State = EvaluationValueState.Resolved,
        Value = value
    };

    /// <summary>
    /// 构造“字段或变量不存在”的结果，用于区分缺失值与解析失败。
    /// </summary>
    public static EvaluationValue Missing(string? error = null) => new()
    {
        State = EvaluationValueState.Missing,
        Error = error ?? "Value is missing."
    };

    /// <summary>
    /// 构造“表达式执行失败”的结果，例如函数参数错误、类型转换失败或除零。
    /// </summary>
    public static EvaluationValue Failed(string error) => new()
    {
        State = EvaluationValueState.Failed,
        Error = error
    };

    /// <summary>
    /// 构造“因条件为 Unknown 而无法确定值”的结果，既不是缺失也不是失败。
    /// </summary>
    public static EvaluationValue Unknown(string error) => new()
    {
        State = EvaluationValueState.Unknown,
        Error = error
    };
}
