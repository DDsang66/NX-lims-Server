using OdmNx.Host.Domain.Enums;
using OdmNx.ParamEngine.Core.Evaluation;

namespace OdmNx.Host.Application.Contracts;

/// <summary>规则编写源 DTO（可编辑源与编译元数据）。</summary>
public sealed record RuleAuthoringSourceDto(
    AuthoringSourceFormat Format,
    string SourceText,
    string? TemplateText,
    string SourceSchemaVersion,
    string CompilerVersion);

/// <summary>Authoring 诊断 DTO。</summary>
public sealed record RuleAuthoringDiagnosticDto(
    string Code,
    string Severity,
    string Message,
    int? Line,
    int? Column,
    string? Path,
    string? RuleId);

/// <summary>单条动作可读描述 DTO。</summary>
public sealed record RuleActionDescriptionDto(
    string TargetParameter,
    string ValueDescription,
    bool IsRequired);

/// <summary>单条规则可读描述 DTO。</summary>
public sealed record RuleDescriptionDto(
    string RuleId,
    string ConditionDescription,
    IReadOnlyList<RuleActionDescriptionDto> Actions);

/// <summary>Authoring 草稿创建/更新结果 DTO。</summary>
public sealed record RuleAuthoringDraftDto(
    RuleSetPublicationDto Publication,
    RuleAuthoringSourceDto Source,
    IReadOnlyList<RuleAuthoringDiagnosticDto> Diagnostics,
    IReadOnlyList<RuleDescriptionDto> Descriptions);

/// <summary>草稿可编辑源回显 DTO。</summary>
public sealed record RuleAuthoringEditDto(
    RuleSetPublicationDto Publication,
    RuleAuthoringSourceDto Source);

/// <summary>Authoring 预览结果 DTO。</summary>
public sealed record RuleAuthoringPreviewDto(
    bool IsValid,
    string? CanonicalJson,
    string? ContentHash,
    IReadOnlyDictionary<string, object?> Parameters,
    IReadOnlyList<RuleMatchTrace> RuleTraces,
    IReadOnlyList<RuleAuthoringDiagnosticDto> Diagnostics,
    IReadOnlyList<RuleDescriptionDto> Descriptions);

/// <summary>从编写源创建规则集发布草稿命令。</summary>
public sealed record CreateRuleAuthoringDraftCommand(
    RuleSetScopeType ScopeType,
    string? ScopeKey,
    string Version,
    string? SchemaVersion,
    AuthoringSourceFormat Format,
    string SourceText,
    string? TemplateText = null,
    string? SourceSchemaVersion = null);

/// <summary>更新草稿可编辑源命令。</summary>
public sealed record UpdateRuleAuthoringSourceCommand(
    Guid PublicationId,
    AuthoringSourceFormat Format,
    string SourceText,
    string? TemplateText = null,
    string? SourceSchemaVersion = null);

/// <summary>Authoring 预览/Dry-run 命令（不落库）。</summary>
public sealed record PreviewRuleAuthoringCommand(
    AuthoringSourceFormat Format,
    string SourceText,
    string? TemplateText = null,
    IReadOnlyDictionary<string, object?>? Conditions = null,
    EvaluationTraceLevel TraceLevel = EvaluationTraceLevel.Rules,
    string? SourceSchemaVersion = null);

/// <summary>条件编译命令：把 DSL 或条件 AST JSON 统一编译为 ConditionNode 规范 JSON。</summary>
public sealed record CompileConditionCommand(
    AuthoringSourceFormat Format,
    string SourceText);

/// <summary>条件编译结果 DTO。</summary>
public sealed record ConditionCompilationDto(
    bool IsValid,
    string? ConditionJson,
    string? Description,
    IReadOnlyList<RuleAuthoringDiagnosticDto> Diagnostics);
