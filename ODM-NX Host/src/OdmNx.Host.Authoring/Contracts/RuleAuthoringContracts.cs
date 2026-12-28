using System.Text.Json.Serialization;
using OdmNx.ParamEngine.Core.Evaluation;

namespace OdmNx.Host.Authoring.Contracts;

/// <summary>Authoring 规则编写源格式。</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum RuleAuthoringFormat
{
    /// <summary>规范 Core RuleSetSnapshot JSON。</summary>
    CanonicalJson = 1,

    /// <summary>结构化 Authoring DTO 模型 JSON。</summary>
    StructuredDtoJson = 2,

    /// <summary>人类友好 DSL 文本。</summary>
    Dsl = 3,

    /// <summary>旧引擎迁移来源（后续可选）。</summary>
    LegacyImported = 4
}

/// <summary>Authoring 诊断级别。</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum RuleAuthoringDiagnosticSeverity
{
    /// <summary>警告，不阻止编译发布。</summary>
    Warning = 1,

    /// <summary>错误，阻止生成可发布快照。</summary>
    Error = 2
}

/// <summary>Authoring 编译/预览稳定版本。</summary>
public static class RuleAuthoringVersion
{
    /// <summary>当前 Authoring 编译器版本。</summary>
    public const string Current = "1.0.0";
}

/// <summary>Authoring 稳定诊断码。</summary>
public static class RuleAuthoringDiagnosticCodes
{
    public const string JsonSyntax = "AUTHORING_JSON_SYNTAX";
    public const string DtoInvalid = "AUTHORING_DTO_INVALID";
    public const string DslSyntax = "AUTHORING_DSL_SYNTAX";
    public const string MacroNotFound = "AUTHORING_MACRO_NOT_FOUND";
    public const string MacroExpansionError = "AUTHORING_MACRO_EXPANSION_ERROR";
    public const string FormatUnsupported = "AUTHORING_FORMAT_UNSUPPORTED";
    public const string ValidationIssuePrefix = "RULESET_";
}

/// <summary>可编辑规则编写源。</summary>
public sealed record RuleAuthoringSource
{
    public RuleAuthoringFormat Format { get; init; } = RuleAuthoringFormat.CanonicalJson;

    public string SourceText { get; init; } = string.Empty;

    public string? TemplateText { get; init; }

    public string SourceSchemaVersion { get; init; } = "1.0";

    public string CompilerVersion { get; init; } = RuleAuthoringVersion.Current;

    public static RuleAuthoringSource FromJson(string json, string? templateText = null)
        => new() { Format = RuleAuthoringFormat.CanonicalJson, SourceText = json, TemplateText = templateText };

    public static RuleAuthoringSource FromStructuredDto(string json, string? templateText = null)
        => new() { Format = RuleAuthoringFormat.StructuredDtoJson, SourceText = json, TemplateText = templateText };

    public static RuleAuthoringSource FromDsl(string dsl, string? templateText = null)
        => new() { Format = RuleAuthoringFormat.Dsl, SourceText = dsl, TemplateText = templateText };
}

/// <summary>单条 Authoring 编译/解析诊断。</summary>
public sealed record RuleAuthoringDiagnostic(
    string Code,
    RuleAuthoringDiagnosticSeverity Severity,
    string Message,
    RuleAuthoringFormat Format,
    int? Line = null,
    int? Column = null,
    string? Path = null,
    string? RuleId = null);

/// <summary>单条动作的可读描述。</summary>
public sealed record RuleActionDescription(
    string TargetParameter,
    string ValueDescription,
    bool IsRequired);

/// <summary>单条规则的可读描述。</summary>
public sealed record RuleDescriptionItem(
    string RuleId,
    string ConditionDescription,
    IReadOnlyList<RuleActionDescription> Actions);

/// <summary>Authoring 编译结果：快照、规范 JSON、哈希、诊断与描述。</summary>
public sealed record RuleAuthoringCompilationResult
{
    public bool IsValid { get; init; }

    public RuleSetSnapshot? Snapshot { get; init; }

    public string? CanonicalJson { get; init; }

    public string? ContentHash { get; init; }

    public IReadOnlyList<RuleAuthoringDiagnostic> Diagnostics { get; init; } =
        Array.Empty<RuleAuthoringDiagnostic>();

    public IReadOnlyList<RuleDescriptionItem> Descriptions { get; init; } =
        Array.Empty<RuleDescriptionItem>();
}

/// <summary>Authoring 预览请求：编译并 Dry-run 但不落库。</summary>
public sealed record RuleAuthoringPreviewRequest
{
    public RuleAuthoringSource Source { get; init; } = new();

    public IReadOnlyDictionary<string, object?> Conditions { get; init; } =
        new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);

    public EvaluationTraceLevel TraceLevel { get; init; } = EvaluationTraceLevel.Rules;
}

/// <summary>Authoring 预览结果。</summary>
public sealed record RuleAuthoringPreviewResult
{
    public RuleAuthoringCompilationResult Compilation { get; init; } = new();

    public IReadOnlyDictionary<string, object?> Parameters { get; init; } =
        new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyList<RuleMatchTrace> RuleTraces { get; init; } = Array.Empty<RuleMatchTrace>();

    public IReadOnlyList<RuleAuthoringDiagnostic> Diagnostics { get; init; } =
        Array.Empty<RuleAuthoringDiagnostic>();
}
