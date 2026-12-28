using OdmNx.Host.Domain.Enums;
using OdmNx.Host.Domain.Primitives;
using OdmNx.Host.Domain.ValueObjects;

namespace OdmNx.Host.Domain.Aggregates.ParameterScopes;

/// <summary>
/// 标准聚合根：声明具体测试/准备标准的作用域角色、所属标准族、可提供能力、
/// 可生产参数贡献与规则集引用（Phase 6 替换为版本化发布快照）。
/// </summary>
public sealed class Standard : AuditableAggregateRoot<StandardId>
{
    private readonly List<string> _providedCapabilities = new();
    private readonly List<StandardParameterContribution> _providedParameters = new();

    private Standard()
    {
    }

    private Standard(
        StandardId id,
        StandardCode code,
        string name,
        StandardFamilyId? familyId,
        string? description,
        string? ruleSetRef,
        ScopeStatus status,
        IEnumerable<string>? providedCapabilities,
        int? sourcePriority)
        : base(id)
    {
        Code = code;
        Name = name;
        FamilyId = familyId;
        Description = description;
        RuleSetRef = ruleSetRef;
        Status = status;
        SourcePriority = sourcePriority;
        _providedCapabilities.AddRange(ScopeValidation.NormalizeCapabilities(providedCapabilities));
    }

    /// <summary>标准代码（人工可读标准编号，如 ISO 12945-1:2020；与系统 StandardId 分离）。</summary>
    public StandardCode Code { get; private set; }

    /// <summary>标准名称。</summary>
    public string Name { get; private set; } = string.Empty;

    /// <summary>描述（可选）。</summary>
    public string? Description { get; private set; }

    /// <summary>所属标准族（可选）。</summary>
    public StandardFamilyId? FamilyId { get; private set; }

    /// <summary>规则集引用占位（Phase 6 映射为作用域规则集发布）。</summary>
    public string? RuleSetRef { get; private set; }

    /// <summary>生命周期状态。</summary>
    public ScopeStatus Status { get; private set; }

    /// <summary>可选来源优先级（越大越优先；null 使用运行时默认值；P8-03）。</summary>
    public int? SourcePriority { get; private set; }

    /// <summary>可提供能力集合（如 PreWashProcedure），只读视图。</summary>
    public IReadOnlyList<string> ProvidedCapabilities => _providedCapabilities.AsReadOnly();

    /// <summary>参数贡献声明集合，只读视图。</summary>
    public IReadOnlyList<StandardParameterContribution> ProvidedParameters => _providedParameters.AsReadOnly();

    /// <summary>创建标准（默认 Draft）；未提供标准代码时回退使用系统标识作为代码（兼容旧配置/测试）。</summary>
    public static Standard Create(
        StandardId id,
        string name,
        StandardFamilyId? familyId = null,
        string? description = null,
        string? ruleSetRef = null,
        ScopeStatus status = ScopeStatus.Draft,
        IEnumerable<string>? providedCapabilities = null,
        int? sourcePriority = null,
        string? standardCode = null)
    {
        ArgumentNullException.ThrowIfNull(id);
        ScopeValidation.ValidateStatus(status);
        ValidateSourcePriority(sourcePriority);

        return new Standard(
            id,
            StandardCode.Create(string.IsNullOrWhiteSpace(standardCode) ? id.Value : standardCode),
            ScopeValidation.NormalizeName(name, "Name"),
            familyId,
            ScopeValidation.NormalizeDescription(description),
            ScopeValidation.NormalizeRuleSetRef(ruleSetRef),
            status,
            providedCapabilities,
            sourcePriority);
    }

    /// <summary>更新标准基本信息与能力集合（标识不可修改；standardCode 为 null 时保持原代码）。</summary>
    public void UpdateBasicInfo(
        string name,
        StandardFamilyId? familyId,
        string? description,
        string? ruleSetRef,
        IEnumerable<string>? providedCapabilities = null,
        int? sourcePriority = null,
        string? standardCode = null)
    {
        ValidateSourcePriority(sourcePriority);
        if (!string.IsNullOrWhiteSpace(standardCode))
            Code = StandardCode.Create(standardCode);
        Name = ScopeValidation.NormalizeName(name, "Name");
        FamilyId = familyId;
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

    /// <summary>新增或更新参数贡献声明（按 ParamName 忽略大小写匹配）。</summary>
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
