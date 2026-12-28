using OdmNx.Host.Domain.Primitives;

namespace OdmNx.Host.Domain.ValueObjects;

/// <summary>
/// 测试项标识：以规范化后的测试项编码为值，比较忽略大小写。
/// </summary>
public sealed class TestItemId : ValueObject
{
    /// <summary>测试项编码最大长度。</summary>
    public const int MaxLength = 64;

    /// <summary>测试项编码值（已去首尾空白）。</summary>
    public string Value { get; }

    private TestItemId(string value)
    {
        Value = value;
    }

    /// <summary>
    /// 创建测试项标识；空白或超长时抛出 <see cref="DomainException"/>。
    /// </summary>
    public static TestItemId Create(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            throw new DomainException("Test item id must not be empty.", "TEST_ITEM_ID_EMPTY");

        var trimmed = value.Trim();
        if (trimmed.Length > MaxLength)
            throw new DomainException(
                $"Test item id length must not exceed {MaxLength} characters.",
                "TEST_ITEM_ID_TOO_LONG");

        return new TestItemId(trimmed);
    }

    /// <summary>标识比较忽略大小写。</summary>
    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return Value.ToLowerInvariant();
    }

    /// <summary>返回测试项编码字符串。</summary>
    public override string ToString() => Value;
}
