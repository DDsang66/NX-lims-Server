namespace OdmNx.Host.Domain.ValueObjects;

/// <summary>买家标识（最大 64、忽略大小写）。</summary>
public sealed class BuyerId : ScopeId
{
    private BuyerId(string value) : base(value)
    {
    }

    /// <summary>创建买家标识。</summary>
    public static BuyerId Create(string? value)
        => new(Normalize(value, "BUYER_ID_EMPTY", "BUYER_ID_TOO_LONG", "Buyer id"));
}

/// <summary>买家套餐标识（最大 64、忽略大小写，在 Buyer 内唯一）。</summary>
public sealed class BuyerPackageId : ScopeId
{
    private BuyerPackageId(string value) : base(value)
    {
    }

    /// <summary>创建套餐标识。</summary>
    public static BuyerPackageId Create(string? value)
        => new(Normalize(value, "BUYER_PACKAGE_ID_EMPTY", "BUYER_PACKAGE_ID_TOO_LONG", "Buyer package id"));
}

/// <summary>买家套餐行标识（最大 64、忽略大小写，在套餐内唯一）。</summary>
public sealed class BuyerPackageLineId : ScopeId
{
    private BuyerPackageLineId(string value) : base(value)
    {
    }

    /// <summary>创建套餐行标识。</summary>
    public static BuyerPackageLineId Create(string? value)
        => new(Normalize(value, "BUYER_PACKAGE_LINE_ID_EMPTY", "BUYER_PACKAGE_LINE_ID_TOO_LONG", "Buyer package line id"));
}
