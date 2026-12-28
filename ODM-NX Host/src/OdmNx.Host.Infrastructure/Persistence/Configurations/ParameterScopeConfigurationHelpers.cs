using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OdmNx.Host.Domain.Aggregates.ParameterScopes;

namespace OdmNx.Host.Infrastructure.Persistence.Configurations;

/// <summary>
/// 参数作用域（Standard / StandardFamily / ProcedureProfile）EF 映射公共辅助。
/// </summary>
internal static class ParameterScopeConfigurationHelpers
{
    /// <summary>配置 owned 参数贡献表（各作用域独立表）。</summary>
    public static void ConfigureContributions<TOwner>(
        OwnedNavigationBuilder<TOwner, StandardParameterContribution> contribution,
        string tableName,
        string ownerForeignKeyColumn,
        string uniqueIndexName)
        where TOwner : class
    {
        contribution.ToTable(tableName);
        contribution.WithOwner().HasForeignKey(ownerForeignKeyColumn);
        contribution.HasKey(x => x.Id);

        contribution.Property(x => x.Id)
            .HasColumnName("id")
            .ValueGeneratedNever();

        contribution.Property(x => x.ParamName)
            .HasColumnName("param_name")
            .HasMaxLength(StandardParameterContribution.ParamNameMaxLength)
            .IsRequired();

        contribution.Property(x => x.IsDefaultProducer)
            .HasColumnName("is_default_producer")
            .IsRequired();

        contribution.Property(x => x.Priority)
            .HasColumnName("priority");

        contribution.Property(x => x.IsSealed)
            .HasColumnName("is_sealed")
            .IsRequired();

        contribution.Property(x => x.IsEligibleAsCondition)
            .HasColumnName("is_eligible_as_condition")
            .IsRequired();

        contribution.Ignore(x => x.RequiredInputs);
        contribution.Property<List<string>>("_requiredInputs")
            .HasColumnName("required_inputs")
            .HasJsonConversion();

        contribution.HasIndex(ownerForeignKeyColumn, nameof(StandardParameterContribution.ParamName))
            .HasDatabaseName(uniqueIndexName)
            .IsUnique();

        contribution.HasIndex(nameof(StandardParameterContribution.ParamName))
            .HasDatabaseName($"IX_{tableName}_param_name");
    }

    /// <summary>配置作用域审计字段与并发令牌。</summary>
    public static void ConfigureAudit<TOwner>(EntityTypeBuilder<TOwner> builder, string capabilitiesFieldName)
        where TOwner : class
    {
        builder.Property<DateTime>("CreatedAtUtc")
            .HasColumnName("created_at_utc")
            .HasUtcConversion()
            .IsRequired();

        builder.Property<DateTime?>("UpdatedAtUtc")
            .HasColumnName("updated_at_utc")
            .HasUtcConversion();

        builder.Property<string?>("CreatedBy")
            .HasColumnName("created_by")
            .HasMaxLength(128);

        builder.Property<string?>("UpdatedBy")
            .HasColumnName("updated_by")
            .HasMaxLength(128);

        builder.Property<byte[]?>("RowVersion")
            .HasColumnName("row_version")
            .IsRowVersion();

        builder.Ignore("ProvidedCapabilities");
        builder.Property<List<string>>(capabilitiesFieldName)
            .HasColumnName("provided_capabilities")
            .HasJsonConversion();
    }
}
