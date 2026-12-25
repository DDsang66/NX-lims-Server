using System.Text.Json.Serialization;

namespace OdmNx.ParamEngine.Core.Evaluation;

/// <summary>
/// Three-valued logic used by the evaluator.
/// Missing or unconvertible values evaluate to Unknown instead of silently false.
/// 对外 JSON 契约固定使用字符串形式（"False" / "True" / "Unknown"）。
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum TruthValue
{
    False = 0,
    True = 1,
    Unknown = 2
}

public static class ThreeValuedLogic
{
    /// <summary>
    /// 三值逻辑“与”：任意一侧为 False 即返回 False；两侧都为 True 才返回 True；其余返回 Unknown。
    /// </summary>
    public static TruthValue And(TruthValue left, TruthValue right)
    {
        if (left == TruthValue.False || right == TruthValue.False)
            return TruthValue.False;

        if (left == TruthValue.True && right == TruthValue.True)
            return TruthValue.True;

        return TruthValue.Unknown;
    }

    /// <summary>
    /// 三值逻辑“或”：任意一侧为 True 即返回 True；两侧都为 False 才返回 False；其余返回 Unknown。
    /// </summary>
    public static TruthValue Or(TruthValue left, TruthValue right)
    {
        if (left == TruthValue.True || right == TruthValue.True)
            return TruthValue.True;

        if (left == TruthValue.False && right == TruthValue.False)
            return TruthValue.False;

        return TruthValue.Unknown;
    }

    /// <summary>
    /// 三值逻辑“非”：True 与 False 互换，Unknown 取反后仍为 Unknown。
    /// </summary>
    public static TruthValue Not(TruthValue value) => value switch
    {
        TruthValue.True => TruthValue.False,
        TruthValue.False => TruthValue.True,
        _ => TruthValue.Unknown
    };

    /// <summary>
    /// 对一组条件结果依次执行“与”运算，遇到 False 时提前结束枚举（短路）。
    /// </summary>
    public static TruthValue AndAll(IEnumerable<TruthValue> values)
    {
        var result = TruthValue.True;
        foreach (var value in values)
        {
            result = And(result, value);
            if (result == TruthValue.False)
                return result;
        }

        return result;
    }

    /// <summary>
    /// 对一组条件结果依次执行“或”运算，遇到 True 时提前结束枚举（短路）。
    /// </summary>
    public static TruthValue OrAll(IEnumerable<TruthValue> values)
    {
        var result = TruthValue.False;
        foreach (var value in values)
        {
            result = Or(result, value);
            if (result == TruthValue.True)
                return result;
        }

        return result;
    }
}
