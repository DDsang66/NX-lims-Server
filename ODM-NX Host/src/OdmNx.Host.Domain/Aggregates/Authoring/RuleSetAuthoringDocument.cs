using OdmNx.Host.Domain.Enums;
using OdmNx.Host.Domain.Primitives;

namespace OdmNx.Host.Domain.Aggregates.Authoring;

/// <summary>
/// 规则集可编辑源文档：与 RuleSetPublication 一对一逻辑关联，保存 JSON/DTO/DSL 原始源与模板文本，
/// 供草稿回显、编辑、重新编译；运行时只消费 RuleSetPublication 中的规范 AST JSON。
/// </summary>
public sealed class RuleSetAuthoringDocument : AuditableAggregateRoot<Guid>
{
    /// <summary>源文本最大长度（4MB）。</summary>
    public const int SourceTextMaxLength = 4 * 1024 * 1024;

    /// <summary>模板文本最大长度（4MB）。</summary>
    public const int TemplateTextMaxLength = 4 * 1024 * 1024;

    /// <summary>版本字段最大长度。</summary>
    public const int VersionMaxLength = 64;

    private RuleSetAuthoringDocument()
    {
    }

    private RuleSetAuthoringDocument(
        Guid id,
        Guid ruleSetPublicationId,
        AuthoringSourceFormat format,
        string sourceText,
        string? templateText,
        string sourceSchemaVersion,
        string compilerVersion)
        : base(id)
    {
        Apply(ruleSetPublicationId, format, sourceText, templateText, sourceSchemaVersion, compilerVersion);
    }

    /// <summary>关联的规则集发布聚合标识。</summary>
    public Guid RuleSetPublicationId { get; private set; }

    /// <summary>源格式。</summary>
    public AuthoringSourceFormat Format { get; private set; }

    /// <summary>可编辑源文本（JSON / DTO JSON / DSL）。</summary>
    public string SourceText { get; private set; } = string.Empty;

    /// <summary>可选编译期模板/宏源文本。</summary>
    public string? TemplateText { get; private set; }

    /// <summary>Authoring 源格式版本。</summary>
    public string SourceSchemaVersion { get; private set; } = "1.0";

    /// <summary>编译时 Authoring 编译器版本。</summary>
    public string CompilerVersion { get; private set; } = "1.0.0";

    /// <summary>创建可编辑源文档。</summary>
    public static RuleSetAuthoringDocument Create(
        Guid ruleSetPublicationId,
        AuthoringSourceFormat format,
        string sourceText,
        string? templateText = null,
        string? sourceSchemaVersion = null,
        string? compilerVersion = null)
        => new(
            Guid.NewGuid(),
            ruleSetPublicationId,
            format,
            sourceText,
            templateText,
            sourceSchemaVersion ?? "1.0",
            compilerVersion ?? "1.0.0");

    /// <summary>更新可编辑源文档内容（Publication 状态检查由应用层负责）。</summary>
    public void UpdateSource(
        AuthoringSourceFormat format,
        string sourceText,
        string? templateText,
        string? sourceSchemaVersion,
        string? compilerVersion)
        => Apply(
            RuleSetPublicationId,
            format,
            sourceText,
            templateText,
            sourceSchemaVersion ?? "1.0",
            compilerVersion ?? "1.0.0");

    private void Apply(
        Guid ruleSetPublicationId,
        AuthoringSourceFormat format,
        string sourceText,
        string? templateText,
        string sourceSchemaVersion,
        string compilerVersion)
    {
        if (ruleSetPublicationId == Guid.Empty)
            throw new DomainException("Rule set publication id is required.", "AUTHORING_DOCUMENT_PUBLICATION_REQUIRED");
        if (!Enum.IsDefined(format))
            throw new DomainException("Authoring source format is not defined.", "AUTHORING_DOCUMENT_FORMAT_INVALID");

        RuleSetPublicationId = ruleSetPublicationId;
        Format = format;
        SourceText = NormalizePreserved(sourceText, SourceTextMaxLength, "Source text", "AUTHORING_DOCUMENT_SOURCE_EMPTY", "AUTHORING_DOCUMENT_SOURCE_TOO_LONG");
        TemplateText = NormalizeOptionalPreserved(templateText, TemplateTextMaxLength, "Template text", "AUTHORING_DOCUMENT_TEMPLATE_TOO_LONG");
        SourceSchemaVersion = NormalizeRequired(sourceSchemaVersion, VersionMaxLength, "Source schema version", "AUTHORING_DOCUMENT_SCHEMA_VERSION_EMPTY", "AUTHORING_DOCUMENT_SCHEMA_VERSION_TOO_LONG");
        CompilerVersion = NormalizeRequired(compilerVersion, VersionMaxLength, "Compiler version", "AUTHORING_DOCUMENT_COMPILER_VERSION_EMPTY", "AUTHORING_DOCUMENT_COMPILER_VERSION_TOO_LONG");
    }

    private static string NormalizePreserved(string? value, int maxLength, string fieldName, string emptyCode, string tooLongCode)
    {
        if (string.IsNullOrWhiteSpace(value))
            throw new DomainException($"{fieldName} must not be empty.", emptyCode);
        if (value.Length > maxLength)
            throw new DomainException($"{fieldName} length must not exceed {maxLength} characters.", tooLongCode);
        return value;
    }

    private static string? NormalizeOptionalPreserved(string? value, int maxLength, string fieldName, string tooLongCode)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;
        if (value.Length > maxLength)
            throw new DomainException($"{fieldName} length must not exceed {maxLength} characters.", tooLongCode);
        return value;
    }

    private static string NormalizeRequired(string? value, int maxLength, string fieldName, string emptyCode, string tooLongCode)
    {
        if (string.IsNullOrWhiteSpace(value))
            throw new DomainException($"{fieldName} must not be empty.", emptyCode);

        var trimmed = value.Trim();
        if (trimmed.Length > maxLength)
            throw new DomainException($"{fieldName} length must not exceed {maxLength} characters.", tooLongCode);

        return trimmed;
    }

    private static string? NormalizeOptional(string? value, int maxLength, string fieldName, string tooLongCode)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;

        var trimmed = value.Trim();
        if (trimmed.Length > maxLength)
            throw new DomainException($"{fieldName} length must not exceed {maxLength} characters.", tooLongCode);

        return trimmed;
    }
}
