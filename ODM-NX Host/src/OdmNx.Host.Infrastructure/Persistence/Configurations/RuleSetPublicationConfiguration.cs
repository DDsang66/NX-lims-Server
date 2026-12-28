using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OdmNx.Host.Domain.Aggregates.Publications;

namespace OdmNx.Host.Infrastructure.Persistence.Configurations;

/// <summary>规则集发布快照表 EF 映射配置。</summary>
public sealed class RuleSetPublicationConfiguration : IEntityTypeConfiguration<RuleSetPublication>
{
    /// <summary>配置 rule_set_publications 表。</summary>
    public void Configure(EntityTypeBuilder<RuleSetPublication> builder)
    {
        builder.ToTable("rule_set_publications");

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();

        builder.Property(x => x.Reference)
            .HasColumnName("reference")
            .HasMaxLength(256)
            .IsRequired();

        builder.Property(x => x.ScopeType)
            .HasConversion<string>()
            .HasColumnName("scope_type")
            .HasMaxLength(32)
            .IsRequired();

        builder.Property(x => x.ScopeKey)
            .HasColumnName("scope_key")
            .HasMaxLength(RuleSetPublication.ScopeKeyMaxLength)
            .IsRequired();

        builder.Property(x => x.Version)
            .HasColumnName("version")
            .HasMaxLength(RuleSetPublication.VersionMaxLength)
            .IsRequired();

        builder.Property(x => x.SchemaVersion)
            .HasColumnName("schema_version")
            .HasMaxLength(RuleSetPublication.SchemaVersionMaxLength)
            .IsRequired();

        builder.Property(x => x.RuleSetJson)
            .HasColumnName("rule_set_json")
            .IsRequired();

        builder.Property(x => x.ContentHash)
            .HasColumnName("content_hash")
            .HasMaxLength(64)
            .IsRequired();

        builder.Property(x => x.Status)
            .HasConversion<string>()
            .HasColumnName("status")
            .HasMaxLength(32)
            .IsRequired();

        builder.Property(x => x.PublishedAtUtc)
            .HasColumnName("published_at_utc")
            .HasUtcConversion();

        builder.Property(x => x.PublishedBy)
            .HasColumnName("published_by")
            .HasMaxLength(RuleSetPublication.ActorMaxLength);

        builder.Property(x => x.ActivatedAtUtc)
            .HasColumnName("activated_at_utc")
            .HasUtcConversion();

        builder.Property(x => x.ActivatedBy)
            .HasColumnName("activated_by")
            .HasMaxLength(RuleSetPublication.ActorMaxLength);

        builder.Property(x => x.CreatedAtUtc)
            .HasColumnName("created_at_utc")
            .HasUtcConversion()
            .IsRequired();
        builder.Property(x => x.UpdatedAtUtc)
            .HasColumnName("updated_at_utc")
            .HasUtcConversion();
        builder.Property(x => x.CreatedBy)
            .HasColumnName("created_by")
            .HasMaxLength(128);
        builder.Property(x => x.UpdatedBy)
            .HasColumnName("updated_by")
            .HasMaxLength(128);
        builder.Property(x => x.RowVersion)
            .HasColumnName("row_version")
            .IsRowVersion();

        builder.HasIndex(x => x.Reference)
            .HasDatabaseName("UX_rule_set_publications_reference")
            .IsUnique();

        builder.HasIndex(x => new { x.ScopeType, x.ScopeKey, x.Status })
            .HasDatabaseName("IX_rule_set_publications_scope_status");
    }
}
