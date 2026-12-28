using OdmNx.Host.Domain.Enums;
using OdmNx.Host.Domain.Primitives;
using OdmNx.Host.Domain.ValueObjects;

namespace OdmNx.Host.Domain.Aggregates.Buyers;

/// <summary>
/// 买家套餐（owned 实体）：承载套餐标识/兼容展示名/版本/状态以及套餐行集合。
/// </summary>
public sealed class BuyerPackage : Entity<Guid>
{
    private readonly List<PackageItemLine> _lines = new();

    private BuyerPackage()
    {
    }

    internal BuyerPackage(
        BuyerPackageId packageId,
        string? menuName,
        string? packageCode,
        string? version,
        ScopeStatus status)
        : base(Guid.NewGuid())
    {
        PackageId = packageId;
        MenuName = NormalizeMenuName(menuName);
        PackageCode = NormalizePackageCode(packageCode);
        Version = NormalizeVersion(version);
        Status = BuyerValidation.ValidateEnum(status, "BUYER_PACKAGE_STATUS_INVALID");
    }

    /// <summary>套餐业务标识（买家内唯一，忽略大小写）。</summary>
    public BuyerPackageId PackageId { get; private set; } = null!;

    /// <summary>展示/兼容名称（旧 MenuName），可选。</summary>
    public string? MenuName { get; private set; }

    /// <summary>套餐编码（可选）。</summary>
    public string? PackageCode { get; private set; }

    /// <summary>套餐版本（默认 "1.0"）。</summary>
    public string Version { get; private set; } = "1.0";

    /// <summary>生命周期状态。</summary>
    public ScopeStatus Status { get; private set; }

    /// <summary>套餐行集合（只读视图）。</summary>
    public IReadOnlyList<PackageItemLine> Lines => _lines.AsReadOnly();

    /// <summary>更新套餐基本信息（PackageId 不可变）。</summary>
    internal void Update(string? menuName, string? packageCode, string? version, ScopeStatus status)
    {
        MenuName = NormalizeMenuName(menuName);
        PackageCode = NormalizePackageCode(packageCode);
        Version = NormalizeVersion(version);
        Status = BuyerValidation.ValidateEnum(status, "BUYER_PACKAGE_STATUS_INVALID");
    }

    /// <summary>添加套餐行；LineId 在套餐内必须唯一（忽略大小写）。</summary>
    internal PackageItemLine AddLine(
        BuyerPackageLineId lineId,
        TestItemId? testItemId,
        StandardFamilyId? standardFamilyId,
        StandardId? standardId,
        string? ruleSetRef,
        int? priority,
        bool isDefault,
        string? description,
        IEnumerable<CapabilityProviderBinding>? capabilityBindings = null)
    {
        ArgumentNullException.ThrowIfNull(lineId);
        if (_lines.Any(line => line.LineId.Equals(lineId)))
        {
            throw new DomainException(
                $"Package line '{lineId.Value}' already exists in package '{PackageId.Value}'.",
                "BUYER_PACKAGE_LINE_DUPLICATE");
        }

        var line = new PackageItemLine(
            lineId,
            testItemId,
            standardFamilyId,
            standardId,
            ruleSetRef,
            priority,
            isDefault,
            description,
            capabilityBindings);
        _lines.Add(line);
        return line;
    }

    /// <summary>更新套餐行；不存在抛出领域异常。</summary>
    internal PackageItemLine UpdateLine(
        BuyerPackageLineId lineId,
        TestItemId? testItemId,
        StandardFamilyId? standardFamilyId,
        StandardId? standardId,
        string? ruleSetRef,
        int? priority,
        bool isDefault,
        string? description,
        IEnumerable<CapabilityProviderBinding>? capabilityBindings = null)
    {
        var line = FindLine(lineId)
            ?? throw new DomainException(
                $"Package line '{lineId?.Value}' was not found in package '{PackageId.Value}'.",
                "BUYER_PACKAGE_LINE_NOT_FOUND");
        line.Update(
            testItemId,
            standardFamilyId,
            standardId,
            ruleSetRef,
            priority,
            isDefault,
            description,
            capabilityBindings);
        return line;
    }

    /// <summary>移除套餐行；不存在返回 false。</summary>
    internal bool RemoveLine(BuyerPackageLineId lineId)
    {
        var line = FindLine(lineId);
        return line is not null && _lines.Remove(line);
    }

    /// <summary>按 LineId 查找套餐行（忽略大小写）。</summary>
    internal PackageItemLine? FindLine(BuyerPackageLineId? lineId)
    {
        if (lineId is null)
            return null;

        return _lines.FirstOrDefault(line => line.LineId.Equals(lineId));
    }

    /// <summary>归一化可选 MenuName。</summary>
    private static string? NormalizeMenuName(string? value)
        => BuyerValidation.NormalizeOptional(
            value,
            BuyerValidation.PackageMenuNameMaxLength,
            "Menu name",
            "BUYER_PACKAGE_MENU_NAME_TOO_LONG");

    /// <summary>归一化可选 PackageCode。</summary>
    private static string? NormalizePackageCode(string? value)
        => BuyerValidation.NormalizeOptional(
            value,
            BuyerValidation.PackageCodeMaxLength,
            "Package code",
            "BUYER_PACKAGE_CODE_TOO_LONG");

    /// <summary>归一化版本，空白回退为 "1.0"。</summary>
    private static string NormalizeVersion(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return "1.0";

        var trimmed = value.Trim();
        if (trimmed.Length > BuyerValidation.VersionMaxLength)
            throw new DomainException(
                $"Package version length must not exceed {BuyerValidation.VersionMaxLength} characters.",
                "BUYER_PACKAGE_VERSION_TOO_LONG");

        return trimmed;
    }
}
