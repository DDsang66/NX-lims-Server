using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OdmNx.Host.Domain.Aggregates.ParameterScopes;
using OdmNx.Host.Domain.ValueObjects;

namespace OdmNx.Host.Infrastructure.Persistence.Configurations;

/// <summary>
/// StandardFamily 作用域 EF 映射配置。
/// </summary>
public sealed class StandardFamilyConfiguration : IEntityTypeConfiguration<StandardFamily>
{
    /// <summary>配置 standard_families 表与参数贡献 owned 表。</summary>
    public void Configure(EntityTypeBuilder<StandardFamily> builder)
    {
        builder.ToTable("standard_families");

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id)
            .HasConversion(
                id => id.Value,
                value => StandardFamilyId.Create(value))
            .HasColumnName("standard_family_id")
            .HasMaxLength(StandardFamilyId.MaxLength)
            .ValueGeneratedNever();

        builder.Property(x => x.Name)
            .HasColumnName("name")
            .HasMaxLength(256)
            .IsRequired();

        builder.Property(x => x.Description)
            .HasColumnName("description")
            .HasMaxLength(2000);

        builder.Property(x => x.RuleSetRef)
            .HasColumnName("rule_set_ref")
            .HasMaxLength(128);

        builder.Property(x => x.Status)
            .HasConversion<string>()
            .HasColumnName("status")
            .HasMaxLength(32)
            .IsRequired();

        builder.Property(x => x.SourcePriority)
            .HasColumnName("source_priority");

        ParameterScopeConfigurationHelpers.ConfigureAudit(builder, "_providedCapabilities");

        builder.OwnsMany(x => x.ProvidedParameters, contribution =>
            ParameterScopeConfigurationHelpers.ConfigureContributions(
                contribution,
                "standard_family_parameter_contributions",
                "standard_family_id",
                "UX_standard_family_parameter_contributions_family_param_name"));
    }
}
