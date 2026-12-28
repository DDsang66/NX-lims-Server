using System.Security.Cryptography;
using System.Text;
using OdmNx.Host.Domain.Enums;
using OdmNx.Host.Domain.Primitives;

namespace OdmNx.Host.Domain.Aggregates.Publications;

/// <summary>
/// 作用域化规则集发布快照聚合根：承载作用域、版本号、Core 规则集 JSON 内容、
/// 内容哈希与 Draft → Published → Active → Archived 生命周期。
/// 已发布/启用内容不可变，版本号与 Reference 创建后不可修改。
/// </summary>
public sealed class RuleSetPublication : AuditableAggregateRoot<Guid>
{
    /// <summary>版本号最大长度。</summary>
    public const int VersionMaxLength = 64;

    /// <summary>作用域 Key 最大长度。</summary>
    public const int ScopeKeyMaxLength = 128;

    /// <summary>表达式 Schema 版本最大长度。</summary>
    public const int SchemaVersionMaxLength = 32;

    /// <summary>规则集 JSON 最大长度（4MB）。</summary>
    public const int RuleSetJsonMaxLength = 4 * 1024 * 1024;

    /// <summary>发布/启用操作人最大长度。</summary>
    public const int ActorMaxLength = 128;

    private RuleSetPublication()
    {
    }

    private RuleSetPublication(
        RuleSetScopeType scopeType,
        string scopeKey,
        string version,
        string schemaVersion,
        string ruleSetJson)
        : base(Guid.NewGuid())
    {
        ScopeType = scopeType;
        ScopeKey = scopeKey;
        Version = version;
        SchemaVersion = schemaVersion;
        RuleSetJson = ruleSetJson;
        ContentHash = ComputeHash(ruleSetJson);
        Reference = BuildReference(scopeType, scopeKey, version);
        Status = RuleSetPublicationStatus.Draft;
    }

    /// <summary>作用域类型。</summary>
    public RuleSetScopeType ScopeType { get; private set; }

    /// <summary>作用域 Key（Global 时为空字符串）。</summary>
    public string ScopeKey { get; private set; } = string.Empty;

    /// <summary>快照版本号（创建后不可变）。</summary>
    public string Version { get; private set; } = string.Empty;

    /// <summary>Core 表达式 AST schema 版本。</summary>
    public string SchemaVersion { get; private set; } = "1.0";

    /// <summary>唯一引用字符串（scopeType:scopeKey@version 或 Global@version），供 IParamRuleSetProvider 定位快照。</summary>
    public string Reference { get; private set; } = string.Empty;

    /// <summary>Core RuleSetSnapshot 的 JSON 文本。</summary>
    public string RuleSetJson { get; private set; } = string.Empty;

    /// <summary>规则集 JSON 内容的 SHA-256 十六进制哈希。</summary>
    public string ContentHash { get; private set; } = string.Empty;

    /// <summary>生命周期状态。</summary>
    public RuleSetPublicationStatus Status { get; private set; }

    /// <summary>发布时间（UTC）。</summary>
    public DateTime? PublishedAtUtc { get; private set; }

    /// <summary>发布人。</summary>
    public string? PublishedBy { get; private set; }

    /// <summary>启用时间（UTC）。</summary>
    public DateTime? ActivatedAtUtc { get; private set; }

    /// <summary>启用人。</summary>
    public string? ActivatedBy { get; private set; }

    /// <summary>
    /// 创建草稿规则集发布快照。
    /// </summary>
    public static RuleSetPublication Create(
        RuleSetScopeType scopeType,
        string? scopeKey,
        string version,
        string? schemaVersion,
        string ruleSetJson)
    {
        ValidateEnum(scopeType, "RULESET_SCOPE_TYPE_INVALID");
        var normalizedScopeKey = NormalizeScopeKey(scopeType, scopeKey);
        var normalizedVersion = NormalizeRequired(version, VersionMaxLength, "Version", "RULESET_VERSION_EMPTY", "RULESET_VERSION_TOO_LONG");
        var normalizedSchemaVersion = string.IsNullOrWhiteSpace(schemaVersion)
            ? "1.0"
            : NormalizeRequired(schemaVersion, SchemaVersionMaxLength, "Schema version", "RULESET_SCHEMA_VERSION_EMPTY", "RULESET_SCHEMA_VERSION_TOO_LONG");
        var normalizedJson = ValidateJson(ruleSetJson);

        return new RuleSetPublication(
            scopeType,
            normalizedScopeKey,
            normalizedVersion,
            normalizedSchemaVersion,
            normalizedJson);
    }

    /// <summary>
    /// 更新草稿内容；仅 Draft 状态允许修改，发布后内容不可变。
    /// </summary>
    public void UpdateDraftContent(string ruleSetJson)
    {
        if (Status != RuleSetPublicationStatus.Draft)
        {
            throw new DomainException(
                $"Rule set publication '{Reference}' is not draft and cannot be modified.",
                "RULESET_NOT_DRAFT");
        }

        RuleSetJson = ValidateJson(ruleSetJson);
        ContentHash = ComputeHash(RuleSetJson);
    }

    /// <summary>发布草稿（Draft → Published），之后内容不可修改。</summary>
    public void Publish(DateTime utcNow, string? actor)
    {
        if (Status != RuleSetPublicationStatus.Draft)
        {
            throw new DomainException(
                $"Rule set publication '{Reference}' must be draft to publish (current: {Status}).",
                "RULESET_INVALID_TRANSITION");
        }

        Status = RuleSetPublicationStatus.Published;
        PublishedAtUtc = DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);
        PublishedBy = NormalizeActor(actor);
    }

    /// <summary>启用已发布快照（Published → Active；Active 幂等）。</summary>
    public void Activate(DateTime utcNow, string? actor)
    {
        if (Status == RuleSetPublicationStatus.Active)
            return;

        if (Status != RuleSetPublicationStatus.Published)
        {
            throw new DomainException(
                $"Rule set publication '{Reference}' must be published to activate (current: {Status}).",
                "RULESET_INVALID_TRANSITION");
        }

        Status = RuleSetPublicationStatus.Active;
        ActivatedAtUtc = DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);
        ActivatedBy = NormalizeActor(actor);
    }

    /// <summary>归档快照（幂等）。</summary>
    public void Archive()
    {
        Status = RuleSetPublicationStatus.Archived;
    }

    /// <summary>构造唯一引用字符串。</summary>
    private static string BuildReference(RuleSetScopeType scopeType, string scopeKey, string version)
        => scopeType == RuleSetScopeType.Global
            ? $"Global@{version}"
            : $"{scopeType}:{scopeKey}@{version}";

    /// <summary>校验并归一化作用域 Key；非 Global 必填。</summary>
    private static string NormalizeScopeKey(RuleSetScopeType scopeType, string? scopeKey)
    {
        if (scopeType == RuleSetScopeType.Global)
            return string.Empty;

        if (string.IsNullOrWhiteSpace(scopeKey))
            throw new DomainException("Scope key must not be empty for non-global scope.", "RULESET_SCOPE_KEY_EMPTY");

        var trimmed = scopeKey.Trim();
        if (trimmed.Length > ScopeKeyMaxLength)
            throw new DomainException(
                $"Scope key length must not exceed {ScopeKeyMaxLength} characters.",
                "RULESET_SCOPE_KEY_TOO_LONG");

        return trimmed;
    }

    /// <summary>校验并归一化规则集 JSON。</summary>
    private static string ValidateJson(string? ruleSetJson)
    {
        if (string.IsNullOrWhiteSpace(ruleSetJson))
            throw new DomainException("Rule set JSON must not be empty.", "RULESET_JSON_EMPTY");

        var trimmed = ruleSetJson.Trim();
        if (trimmed.Length > RuleSetJsonMaxLength)
            throw new DomainException(
                $"Rule set JSON length must not exceed {RuleSetJsonMaxLength} characters.",
                "RULESET_JSON_TOO_LONG");

        return trimmed;
    }

    /// <summary>计算内容 SHA-256 哈希。</summary>
    private static string ComputeHash(string content)
        => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(content))).ToLowerInvariant();

    /// <summary>校验并归一化操作人。</summary>
    private static string? NormalizeActor(string? actor)
    {
        if (string.IsNullOrWhiteSpace(actor))
            return null;

        var trimmed = actor.Trim();
        if (trimmed.Length > ActorMaxLength)
            throw new DomainException(
                $"Actor length must not exceed {ActorMaxLength} characters.",
                "RULESET_ACTOR_TOO_LONG");

        return trimmed;
    }

    private static string NormalizeRequired(
        string? value,
        int maxLength,
        string fieldName,
        string emptyCode,
        string tooLongCode)
    {
        if (string.IsNullOrWhiteSpace(value))
            throw new DomainException($"{fieldName} must not be empty.", emptyCode);

        var trimmed = value.Trim();
        if (trimmed.Length > maxLength)
            throw new DomainException(
                $"{fieldName} length must not exceed {maxLength} characters.",
                tooLongCode);

        return trimmed;
    }

    private static void ValidateEnum<TEnum>(TEnum value, string code) where TEnum : struct, Enum
    {
        if (!Enum.IsDefined(value))
            throw new DomainException($"Enum value for {typeof(TEnum).Name} is not defined.", code);
    }
}
