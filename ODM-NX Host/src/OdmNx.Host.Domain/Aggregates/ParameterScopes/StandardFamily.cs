using OdmNx.Host.Domain.Enums;
using OdmNx.Host.Domain.Primitives;
using OdmNx.Host.Domain.ValueObjects;

namespace OdmNx.Host.Domain.Aggregates.ParameterScopes;

/// <summary>
/// 标准族聚合根：对一组标准做分组，可声明族级角色、提供能力、参数贡献与规则集引用。
/// </summary>
public sealed class StandardFamily : AuditableAggregateRoot<StandardFamilyId>
{
    private readonly List<string> _providedCapabilities = new();
    private readonly List<StandardParameterContribution> _providedParameters = new();

    private StandardFamily()
    {
    }

    private StandardFamily(
        StandardFamilyId id,
        string name,
        string? description,
        string? ruleSetRef,
        ScopeStatus status,
        IEnumerable<string>? providedCapabilities,
        int? sourcePriority)
        : base(id)
    {
        Name = name;
        Description = description;
        RuleSetRef = ruleSetRef;
        Status = status;
        SourcePriority = sourcePriority;
        _providedCapabilities.AddRange(ScopeValidation.NormalizeCapabilities(providedCapabilities));
    }

    /// <summary>标准族编码（与标识一致）。</summary>
    public string Code => Id.Value;

    /// <summary>标准族名称。</summary>
    public string Name { get; private set; } = string.Empty;

    /// <summary>描述（可选）。</summary>
    public string? Description { get; private set; }

    /// <summary>规则集引用占位。</summary>
    public string? RuleSetRef { get; private set; }

    /// <summary>生命周期状态。</summary>
    public ScopeStatus Status { get; private set; }

    /// <summary>可选来源优先级（越大越优先；null 使用运行时默认值；P8-03）。</summary>
    public int? SourcePriority { get; private set; }

    /// <summary>可提供能力集合（只读视图）。</summary>
    public IReadOnlyList<string> ProvidedCapabilities => _providedCapabilities.AsReadOnly();

    /// <summary>参数贡献声明集合（只读视图）。</summary>
    public IReadOnlyList<StandardParameterContribution> ProvidedParameters => _providedParameters.AsReadOnly();

    /// <summary>创建标准族（默认 Draft）。</summary>
    public static StandardFamily Create(
        StandardFamilyId id,
        string name,
        string? description = null,
        string? ruleSetRef = null,
        ScopeStatus status = ScopeStatus.Draft,
        IEnumerable<string>? providedCapabilities = null,
        int? sourcePriority = null)
    {
        ArgumentNullException.ThrowIfNull(id);
        ScopeValidation.ValidateStatus(status);
        ValidateSourcePriority(sourcePriority);

        return new StandardFamily(
            id,
            ScopeValidation.NormalizeName(name, "Name"),
            ScopeValidation.NormalizeDescription(description),
            ScopeValidation.NormalizeRuleSetRef(ruleSetRef),
            status,
            providedCapabilities,
            sourcePriority);
    }

    /// <summary>更新标准族基本信息与能力集合。</summary>
    public void UpdateBasicInfo(
        string name,
        string? description,
        string? ruleSetRef,
        IEnumerable<string>? providedCapabilities = null,
        int? sourcePriority = null)
    {
        ValidateSourcePriority(sourcePriority);
        Name = ScopeValidation.NormalizeName(name, "Name");
        Description = ScopeValidation.NormalizeDescription(description);
        RuleSetRef = ScopeValidation.NormalizeRuleSetRef(ruleSetRef);
        SourcePriority = sourcePriority;

        _providedCapabilities.Clear();
        _providedCapabilities.AddRange(ScopeValidation.NormalizeCapabilities(providedCapabilities));
    }

    private static void ValidateSourcePriority(int? sourcePriority)
    {
        if (sourcePriority is < 0)
            throw new DomainException("Source priority must be >= 0.", "SCOPE_SOURCE_PRIORITY_INVALID");
    }

    /// <summary>变更生命周期状态。</summary>
    public void ChangeStatus(ScopeStatus status)
    {
        ScopeValidation.ValidateStatus(status);
        Status = status;
    }

    /// <summary>添加能力；重复时返回 false。</summary>
    public bool AddCapability(string capability)
        => ScopeValidation.AddCapability(_providedCapabilities, capability);

    /// <summary>移除能力；不存在返回 false。</summary>
    public bool RemoveCapability(string capability)
        => ScopeValidation.RemoveCapability(_providedCapabilities, capability);

    /// <summary>新增或更新参数贡献声明。</summary>
    public StandardParameterContribution SetContribution(
        string paramName,
        bool isDefaultProducer = false,
        int? priority = null,
        IEnumerable<string>? requiredInputs = null,
        bool isSealed = false,
        bool isEligibleAsCondition = true)
    {
        var existing = FindContribution(paramName);
        if (existing is not null)
        {
            existing.Update(
                isDefaultProducer,
                priority,
                requiredInputs,
                isSealed,
                isEligibleAsCondition);
            return existing;
        }

        var contribution = new StandardParameterContribution(
            paramName,
            isDefaultProducer,
            priority,
            requiredInputs,
            isSealed,
            isEligibleAsCondition);
        _providedParameters.Add(contribution);
        return contribution;
    }

    /// <summary>移除指定参数贡献声明；不存在返回 false。</summary>
    public bool RemoveContribution(string paramName)
    {
        var existing = FindContribution(paramName);
        return existing is not null && _providedParameters.Remove(existing);
    }

    /// <summary>按参数名查找贡献声明（忽略大小写）。</summary>
    public StandardParameterContribution? FindContribution(string? paramName)
    {
        if (string.IsNullOrWhiteSpace(paramName))
            return null;

        return _providedParameters.FirstOrDefault(item =>
            string.Equals(item.ParamName, paramName.Trim(), StringComparison.OrdinalIgnoreCase));
    }
}
