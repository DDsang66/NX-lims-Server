using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using OdmNx.Host.Domain.Aggregates.ParameterScopes;
using OdmNx.Host.Domain.ValueObjects;

namespace OdmNx.Host.Infrastructure.Persistence.Configurations;

/// <summary>
/// Standard 作用域 EF 映射配置。
/// </summary>
public sealed class StandardConfiguration : IEntityTypeConfiguration<Standard>
{
    /// <summary>配置 standards 表与参数贡献 owned 表。</summary>
    public void Configure(EntityTypeBuilder<Standard> builder)
    {
        builder.ToTable("standards");

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id)
            .HasConversion(
                id => id.Value,
                value => StandardId.Create(value))
            .HasColumnName("standard_id")
            .HasMaxLength(StandardId.MaxLength)
            .ValueGeneratedNever();

        builder.Property(x => x.Name)
            .HasColumnName("name")
            .HasMaxLength(256)
            .IsRequired();

        builder.Property(x => x.Description)
            .HasColumnName("description")
            .HasMaxLength(2000);

        builder.Property(x => x.Code)
            .HasConversion(
                code => code.Value,
                value => StandardCode.Create(value))
            .HasColumnName("standard_code")
            .HasMaxLength(StandardCode.MaxLength)
            .IsRequired();

        builder.HasIndex(x => x.Code)
            .IsUnique()
            .HasDatabaseName("UX_standards_standard_code");

        var familyConverter = new ValueConverter<StandardFamilyId?, string?>(
            id => id == null ? null : id.Value,
            value => string.IsNullOrWhiteSpace(value) ? null : StandardFamilyId.Create(value));
        builder.Property(x => x.FamilyId)
            .HasConversion(familyConverter)
            .HasColumnName("family_id")
            .HasMaxLength(StandardFamilyId.MaxLength);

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
                "standard_parameter_contributions",
                "standard_id",
                "UX_standard_parameter_contributions_standard_param_name"));
    }
}
