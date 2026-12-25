namespace OdmNx.ParamEngine.Infrastructure.Persistence.Entities;

/// <summary>
/// Published, immutable rule-set snapshot. Runtime evaluation reads from this table by version.
/// Draft editing tables can be added separately without changing this runtime boundary.
/// </summary>
public sealed class RuleSetVersionRecord
{
    public Guid Id { get; set; }

    public string Version { get; set; } = string.Empty;

    public string SchemaVersion { get; set; } = "1.0";

    public string PayloadJson { get; set; } = "{}";

    public bool IsActive { get; set; }

    public DateTimeOffset PublishedAtUtc { get; set; }
}
