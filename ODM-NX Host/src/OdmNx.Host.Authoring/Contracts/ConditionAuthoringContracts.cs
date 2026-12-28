using System.Text.Json.Serialization;

namespace OdmNx.Host.Authoring.Contracts;

/// <summary>条件编写请求：DSL 文本或条件 AST JSON。</summary>
public sealed record ConditionAuthoringRequest
{
    public RuleAuthoringFormat Format { get; init; } = RuleAuthoringFormat.Dsl;

    public string SourceText { get; init; } = string.Empty;
}

/// <summary>条件编译结果：规范 ConditionNode JSON、可读描述与诊断。</summary>
public sealed record ConditionAuthoringResult
{
    public bool IsValid { get; init; }

    public string? ConditionJson { get; init; }

    public string? Description { get; init; }

    public IReadOnlyList<RuleAuthoringDiagnostic> Diagnostics { get; init; } =
        Array.Empty<RuleAuthoringDiagnostic>();
}
