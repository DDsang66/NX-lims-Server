using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OdmNx.Host.Domain.Aggregates.Policies;

namespace OdmNx.Host.Infrastructure.Persistence.Configurations;

/// <summary>需求策略表 EF 映射配置。</summary>
public sealed class RequirementPolicyConfiguration : IEntityTypeConfiguration<RequirementPolicy>
{
    /// <summary>配置 requirement_policies 表。</summary>
    public void Configure(EntityTypeBuilder<RequirementPolicy> builder)
    {
        builder.ToTable("requirement_policies");

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();

        builder.Property(x => x.PolicyKey)
            .HasColumnName("policy_key")
            .HasMaxLength(64)
            .IsRequired();

        builder.Property(x => x.ScopeType)
            .HasConversion<string>()
            .HasColumnName("scope_type")
            .HasMaxLength(32)
            .IsRequired();

        builder.Property(x => x.ScopeKey)
            .HasColumnName("scope_key")
            .HasMaxLength(128)
            .IsRequired();

        builder.Property(x => x.RuleSetPublicationId)
            .HasColumnName("rule_set_publication_id")
            .IsRequired();

        builder.Property(x => x.IsEnabled)
            .HasColumnName("is_enabled")
            .IsRequired();

        builder.Property(x => x.Status)
            .HasConversion<string>()
            .HasColumnName("status")
            .HasMaxLength(32)
            .IsRequired();

        ConfigureAudit(builder);

        builder.HasIndex(x => new { x.ScopeType, x.ScopeKey, x.PolicyKey })
            .HasDatabaseName("UX_requirement_policies_scope_key")
            .IsUnique();

        builder.HasIndex(x => x.RuleSetPublicationId)
            .HasDatabaseName("IX_requirement_policies_publication_id");
    }

    private static void ConfigureAudit(EntityTypeBuilder<RequirementPolicy> builder)
    {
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
    }
}

/// <summary>适用性策略表 EF 映射配置。</summary>
public sealed class ApplicabilityPolicyConfiguration : IEntityTypeConfiguration<ApplicabilityPolicy>
{
    /// <summary>配置 applicability_policies 表。</summary>
    public void Configure(EntityTypeBuilder<ApplicabilityPolicy> builder)
    {
        builder.ToTable("applicability_policies");

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();

        builder.Property(x => x.PolicyKey)
            .HasColumnName("policy_key")
            .HasMaxLength(64)
            .IsRequired();

        builder.Property(x => x.ScopeType)
            .HasConversion<string>()
            .HasColumnName("scope_type")
            .HasMaxLength(32)
            .IsRequired();

        builder.Property(x => x.ScopeKey)
            .HasColumnName("scope_key")
            .HasMaxLength(128)
            .IsRequired();

        builder.Property(x => x.TargetType)
            .HasConversion<string>()
            .HasColumnName("target_type")
            .HasMaxLength(32)
            .IsRequired();

        builder.Property(x => x.TargetKey)
            .HasColumnName("target_key")
            .HasMaxLength(ApplicabilityPolicy.TargetKeyMaxLength);

        builder.Property(x => x.ConditionJson)
            .HasColumnName("condition_json")
            .IsRequired();

        builder.Property(x => x.Outcome)
            .HasConversion<string>()
            .HasColumnName("outcome")
            .HasMaxLength(32)
            .IsRequired();

        builder.Property(x => x.ReasonCode)
            .HasColumnName("reason_code")
            .HasMaxLength(ApplicabilityPolicy.ReasonCodeMaxLength)
            .IsRequired();

        builder.Property(x => x.ReasonText)
            .HasColumnName("reason_text")
            .HasMaxLength(ApplicabilityPolicy.ReasonTextMaxLength);

        builder.Property(x => x.Version)
            .HasColumnName("version")
            .HasMaxLength(ApplicabilityPolicy.VersionMaxLength)
            .IsRequired();

        builder.Property(x => x.Status)
            .HasConversion<string>()
            .HasColumnName("status")
            .HasMaxLength(32)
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

        builder.HasIndex(x => new { x.ScopeType, x.ScopeKey, x.PolicyKey, x.Version })
            .HasDatabaseName("UX_applicability_policies_scope_key_version")
            .IsUnique();
    }
}
