namespace OdmNx.Host.Domain.Primitives;

/// <summary>
/// 值对象基类：按组件值判断相等，不具备独立身份标识。
/// </summary>
public abstract class ValueObject
{
    /// <summary>
    /// 返回参与相等性比较与哈希计算的组件序列；派生类必须保证组件不可变。
    /// </summary>
    protected abstract IEnumerable<object?> GetEqualityComponents();

    /// <summary>
    /// 类型相同且全部组件相等时视为相等。
    /// </summary>
    public override bool Equals(object? obj)
    {
        if (obj is null || obj.GetType() != GetType())
            return false;

        return GetEqualityComponents().SequenceEqual(((ValueObject)obj).GetEqualityComponents());
    }

    /// <summary>
    /// 基于组件序列计算哈希码。
    /// </summary>
    public override int GetHashCode()
        => GetEqualityComponents().Aggregate(0, (hash, component) => HashCode.Combine(hash, component));

    /// <summary>按组件值判断两个值对象是否相等。</summary>
    public static bool operator ==(ValueObject? left, ValueObject? right)
        => left is null ? right is null : left.Equals(right);

    /// <summary>按组件值判断两个值对象是否不相等。</summary>
    public static bool operator !=(ValueObject? left, ValueObject? right)
        => !(left == right);
}
