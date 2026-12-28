using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OdmNx.Host.Domain.Aggregates.Authoring;

namespace OdmNx.Host.Infrastructure.Persistence.Configurations;

/// <summary>规则集可编辑源文档表 EF 映射配置。</summary>
public sealed class RuleSetAuthoringDocumentConfiguration : IEntityTypeConfiguration<RuleSetAuthoringDocument>
{
    /// <summary>配置 rule_set_authoring_documents 表。</summary>
    public void Configure(EntityTypeBuilder<RuleSetAuthoringDocument> builder)
    {
        builder.ToTable("rule_set_authoring_documents");

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();

        builder.Property(x => x.RuleSetPublicationId)
            .HasColumnName("rule_set_publication_id")
            .IsRequired();

        builder.Property(x => x.Format)
            .HasConversion<string>()
            .HasColumnName("source_format")
            .HasMaxLength(32)
            .IsRequired();

        builder.Property(x => x.SourceText)
            .HasColumnName("source_text")
            .IsRequired();

        builder.Property(x => x.TemplateText)
            .HasColumnName("template_text");

        builder.Property(x => x.SourceSchemaVersion)
            .HasColumnName("source_schema_version")
            .HasMaxLength(RuleSetAuthoringDocument.VersionMaxLength)
            .IsRequired();

        builder.Property(x => x.CompilerVersion)
            .HasColumnName("compiler_version")
            .HasMaxLength(RuleSetAuthoringDocument.VersionMaxLength)
            .IsRequired();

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

        builder.HasIndex(x => x.RuleSetPublicationId)
            .HasDatabaseName("UX_rule_set_authoring_documents_publication_id")
            .IsUnique();
    }
}
