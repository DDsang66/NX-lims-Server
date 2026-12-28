using OdmNx.Host.Domain.Primitives;

namespace OdmNx.Host.Domain.Aggregates.ParameterScopes;

/// <summary>
/// 作用域参数贡献声明（owned 实体）：声明某个 Standard / StandardFamily / ProcedureProfile
/// 能产出哪些参数，以及默认生产者、优先级和依赖输入；具体怎么算由作用域规则集快照实现。
/// </summary>
public sealed class StandardParameterContribution : Entity<Guid>
{
    /// <summary>参数名最大长度。</summary>
    public const int ParamNameMaxLength = 128;

    /// <summary>依赖输入名最大长度。</summary>
    public const int RequiredInputMaxLength = 128;

    private readonly List<string> _requiredInputs = new();

    private StandardParameterContribution()
    {
    }

    internal StandardParameterContribution(
        string paramName,
        bool isDefaultProducer,
        int? priority,
        IEnumerable<string>? requiredInputs,
        bool isSealed = false,
        bool isEligibleAsCondition = true)
        : base(Guid.NewGuid())
    {
        ParamName = NormalizeParamName(paramName);
        IsDefaultProducer = isDefaultProducer;
        Priority = ValidatePriority(priority);
        ReplaceRequiredInputs(requiredInputs);
        IsSealed = isSealed;
        IsEligibleAsCondition = isEligibleAsCondition;
    }

    /// <summary>引用的全局参数名（不可变）。</summary>
    public string ParamName { get; private set; } = string.Empty;

    /// <summary>多标准/多生产者同时声明同参数时是否默认主生产者。</summary>
    public bool IsDefaultProducer { get; private set; }

    /// <summary>同参数多生产者竞争时的默认优先级（可选，>= 0；数值越小越优先，具体语义由宿主解析器解释）。</summary>
    public int? Priority { get; private set; }

    /// <summary>依赖的输入条件/参数名集合（只读视图）。</summary>
    public IReadOnlyList<string> RequiredInputs => _requiredInputs.AsReadOnly();

    /// <summary>该作用域产出此参数时是否作为 sealed 终值（后续来源不可覆盖）。</summary>
    public bool IsSealed { get; private set; }

    /// <summary>该作用域产出的参数是否允许回流到后续规则层条件（默认 true；P8-05）。</summary>
    public bool IsEligibleAsCondition { get; private set; } = true;

    /// <summary>更新贡献声明的默认生产者、优先级、依赖输入、seal 与条件可见性（ParamName 不可变）。</summary>
    internal void Update(
        bool isDefaultProducer,
        int? priority,
        IEnumerable<string>? requiredInputs,
        bool isSealed = false,
        bool isEligibleAsCondition = true)
    {
        IsDefaultProducer = isDefaultProducer;
        Priority = ValidatePriority(priority);
        ReplaceRequiredInputs(requiredInputs);
        IsSealed = isSealed;
        IsEligibleAsCondition = isEligibleAsCondition;
    }

    /// <summary>校验并归一化参数名。</summary>
    public static string NormalizeParamName(string? paramName)
    {
        if (string.IsNullOrWhiteSpace(paramName))
            throw new DomainException("Contribution parameter name must not be empty.", "SCOPE_CONTRIBUTION_PARAM_EMPTY");

        var trimmed = paramName.Trim();
        if (trimmed.Length > ParamNameMaxLength)
            throw new DomainException(
                $"Contribution parameter name length must not exceed {ParamNameMaxLength} characters.",
                "SCOPE_CONTRIBUTION_PARAM_TOO_LONG");

        return trimmed;
    }

    /// <summary>校验优先级（允许 null，非 null 时 >= 0）。</summary>
    private static int? ValidatePriority(int? priority)
    {
        if (priority is < 0)
            throw new DomainException("Contribution priority must be >= 0.", "SCOPE_CONTRIBUTION_PRIORITY_INVALID");

        return priority;
    }

    /// <summary>归一化并替换依赖输入集合，去重（忽略大小写）。</summary>
    private void ReplaceRequiredInputs(IEnumerable<string>? requiredInputs)
    {
        var normalized = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (requiredInputs != null)
        {
            foreach (var input in requiredInputs)
            {
                if (string.IsNullOrWhiteSpace(input))
                    throw new DomainException("Required input name must not be empty.", "SCOPE_REQUIRED_INPUT_EMPTY");

                var trimmed = input.Trim();
                if (trimmed.Length > RequiredInputMaxLength)
                    throw new DomainException(
                        $"Required input name length must not exceed {RequiredInputMaxLength} characters.",
                        "SCOPE_REQUIRED_INPUT_TOO_LONG");

                if (seen.Add(trimmed))
                    normalized.Add(trimmed);
            }
        }

        _requiredInputs.Clear();
        _requiredInputs.AddRange(normalized);
    }
}
