using OdmNx.Host.Domain.Enums;
using OdmNx.Host.Domain.Primitives;
using OdmNx.Host.Domain.ValueObjects;

namespace OdmNx.Host.Domain.Aggregates.TestItems;

/// <summary>
/// 测试项参数需求项：引用全局参数定义（按 ParamName），声明必填性、缺失策略、
/// 常量默认值与首选生产作用域；不内嵌参数类型/单位等 schema 定义。
/// </summary>
public sealed class TestItemParameterRequirement : Entity<Guid>
{
    /// <summary>首选作用域标识的最大长度。</summary>
    public const int SourcePreferenceMaxLength = 128;

    /// <summary>来源优先级列表最大项数。</summary>
    public const int SourcePrecedenceMaxCount = 16;

    private readonly List<ParameterSourceKind> _sourcePrecedence = new();

    private TestItemParameterRequirement()
    {
    }

    internal TestItemParameterRequirement(
        string paramName,
        bool isRequired,
        RequirementMissingPolicy missingPolicy,
        object? defaultValue,
        string? sourcePreference,
        bool isSealed = false,
        IEnumerable<ParameterSourceKind>? sourcePrecedence = null,
        bool isEligibleAsCondition = true)
        : base(Guid.NewGuid())
    {
        ParamName = NormalizeParamName(paramName);
        IsRequired = isRequired;
        MissingPolicy = missingPolicy;
        DefaultValue = defaultValue;
        SourcePreference = NormalizeSourcePreference(sourcePreference);
        IsSealed = isSealed;
        ReplaceSourcePrecedence(sourcePrecedence);
        IsEligibleAsCondition = isEligibleAsCondition;
        ValidatePolicyAndDefault();
    }

    /// <summary>引用的全局参数名（不可变）。</summary>
    public string ParamName { get; private set; } = string.Empty;

    /// <summary>是否必填。</summary>
    public bool IsRequired { get; private set; }

    /// <summary>缺失处理策略。</summary>
    public RequirementMissingPolicy MissingPolicy { get; private set; }

    /// <summary>常量默认值（仅 UseDefault 策略时允许非 null）。</summary>
    public object? DefaultValue { get; private set; }

    /// <summary>多标准/多生产者时的首选作用域标识（可选，如 StandardId / StandardFamilyId）。</summary>
    public string? SourcePreference { get; private set; }

    /// <summary>需求级 sealed 声明：产出值作为终值，不向依赖参数继承。</summary>
    public bool IsSealed { get; private set; }

    /// <summary>是否允许该参数回流到后续规则层条件上下文（默认 true；P8-05）。</summary>
    public bool IsEligibleAsCondition { get; private set; } = true;

    /// <summary>需求级自定义来源优先级（从高到低）；为空时使用运行时默认优先级。</summary>
    public IReadOnlyList<ParameterSourceKind> SourcePrecedence => _sourcePrecedence.AsReadOnly();

    /// <summary>
    /// 更新需求项的必填性、缺失策略、默认值、首选作用域、sealed、来源优先级与条件可见性。
    /// </summary>
    internal void Update(
        bool isRequired,
        RequirementMissingPolicy missingPolicy,
        object? defaultValue,
        string? sourcePreference,
        bool? isSealed = null,
        IEnumerable<ParameterSourceKind>? sourcePrecedence = null,
        bool? isEligibleAsCondition = null)
    {
        ValidateMissingPolicy(missingPolicy);

        IsRequired = isRequired;
        MissingPolicy = missingPolicy;
        DefaultValue = defaultValue;
        SourcePreference = NormalizeSourcePreference(sourcePreference);
        if (isSealed.HasValue)
            IsSealed = isSealed.Value;
        if (sourcePrecedence is not null)
            ReplaceSourcePrecedence(sourcePrecedence);
        if (isEligibleAsCondition.HasValue)
            IsEligibleAsCondition = isEligibleAsCondition.Value;
        ValidatePolicyAndDefault();
    }

    private void ReplaceSourcePrecedence(IEnumerable<ParameterSourceKind>? values)
    {
        var normalized = new List<ParameterSourceKind>();
        if (values is not null)
        {
            foreach (var value in values)
            {
                if (!Enum.IsDefined(value))
                    throw new DomainException("Source precedence kind is not defined.", "TEST_ITEM_REQUIREMENT_SOURCE_PRECEDENCE_INVALID");
                if (!normalized.Contains(value))
                    normalized.Add(value);
            }
        }

        if (normalized.Count > SourcePrecedenceMaxCount)
            throw new DomainException(
                $"Source precedence count must not exceed {SourcePrecedenceMaxCount}.",
                "TEST_ITEM_REQUIREMENT_SOURCE_PRECEDENCE_TOO_MANY");

        _sourcePrecedence.Clear();
        _sourcePrecedence.AddRange(normalized);
    }

    /// <summary>校验并归一化参数名。</summary>
    public static string NormalizeParamName(string? paramName)
    {
        if (string.IsNullOrWhiteSpace(paramName))
            throw new DomainException("Requirement parameter name must not be empty.", "TEST_ITEM_REQUIREMENT_PARAM_NAME_EMPTY");

        var trimmed = paramName.Trim();
        if (trimmed.Length > ParamDefinitionId.MaxLength)
            throw new DomainException(
                $"Requirement parameter name length must not exceed {ParamDefinitionId.MaxLength} characters.",
                "TEST_ITEM_REQUIREMENT_PARAM_NAME_TOO_LONG");

        return trimmed;
    }

    /// <summary>校验缺失策略枚举合法。</summary>
    internal static void ValidateMissingPolicy(RequirementMissingPolicy missingPolicy)
    {
        if (!Enum.IsDefined(missingPolicy))
            throw new DomainException("Requirement missing policy is not defined.", "TEST_ITEM_MISSING_POLICY_INVALID");
    }

    /// <summary>校验 UseDefault 与 DefaultValue 的一致性。</summary>
    private void ValidatePolicyAndDefault()
    {
        ValidateMissingPolicy(MissingPolicy);
        if (MissingPolicy == RequirementMissingPolicy.UseDefault && DefaultValue is null)
            throw new DomainException(
                $"Requirement '{ParamName}' with UseDefault policy must provide a default value.",
                "TEST_ITEM_REQUIREMENT_DEFAULT_REQUIRED");

        if (MissingPolicy != RequirementMissingPolicy.UseDefault && DefaultValue is not null)
            throw new DomainException(
                $"Requirement '{ParamName}' can only set default value when MissingPolicy is UseDefault.",
                "TEST_ITEM_REQUIREMENT_DEFAULT_NOT_ALLOWED");
    }

    /// <summary>归一化可选的首选作用域标识。</summary>
    private static string? NormalizeSourcePreference(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;

        var trimmed = value.Trim();
        if (trimmed.Length > SourcePreferenceMaxLength)
            throw new DomainException(
                $"Source preference length must not exceed {SourcePreferenceMaxLength} characters.",
                "TEST_ITEM_REQUIREMENT_SOURCE_TOO_LONG");

        return trimmed;
    }
}
