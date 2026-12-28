using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OdmNx.Host.Domain.Aggregates.ParameterScopes;
using OdmNx.Host.Domain.ValueObjects;

namespace OdmNx.Host.Infrastructure.Persistence.Configurations;

/// <summary>
/// ProcedureProfile 作用域 EF 映射配置。
/// </summary>
public sealed class ProcedureProfileConfiguration : IEntityTypeConfiguration<ProcedureProfile>
{
    /// <summary>配置 procedure_profiles 表与参数贡献 owned 表。</summary>
    public void Configure(EntityTypeBuilder<ProcedureProfile> builder)
    {
        builder.ToTable("procedure_profiles");

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id)
            .HasConversion(
                id => id.Value,
                value => ProcedureProfileId.Create(value))
            .HasColumnName("procedure_profile_id")
            .HasMaxLength(ProcedureProfileId.MaxLength)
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
                "procedure_profile_parameter_contributions",
                "procedure_profile_id",
                "UX_procedure_profile_parameter_contributions_profile_param_name"));
    }
}
