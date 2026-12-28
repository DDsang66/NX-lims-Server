using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OdmNx.Host.Domain.Aggregates.ParamDefinitions;
using OdmNx.Host.Domain.ValueObjects;
using OdmNx.Host.Infrastructure.Persistence.Converters;

namespace OdmNx.Host.Infrastructure.Persistence.Configurations;

/// <summary>
/// 全局参数目录 param_definitions 表 EF 映射配置。
/// </summary>
public sealed class ParamDefinitionConfiguration : IEntityTypeConfiguration<ParamDefinition>
{
    /// <summary>配置参数定义表映射、转换器与字段约束。</summary>
    public void Configure(EntityTypeBuilder<ParamDefinition> builder)
    {
        builder.ToTable("param_definitions", table =>
            table.HasCheckConstraint(
                "CK_param_definitions_precision",
                "[precision] IS NULL OR ([precision] >= 0 AND [precision] <= 28)"));

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id)
            .HasConversion(
                id => id.Value,
                value => ParamDefinitionId.Create(value))
            .HasColumnName("param_name")
            .HasMaxLength(ParamDefinitionId.MaxLength)
            .ValueGeneratedNever();

        builder.Property(x => x.ValueType)
            .HasConversion<string>()
            .HasColumnName("value_type")
            .HasMaxLength(32)
            .IsRequired();

        builder.Property(x => x.Unit)
            .HasColumnName("unit")
            .HasMaxLength(ParamDefinition.UnitMaxLength);

        builder.Property(x => x.Precision)
            .HasColumnName("precision");

        builder.Property(x => x.DisplayName)
            .HasColumnName("display_name")
            .HasMaxLength(ParamDefinition.DisplayNameMaxLength)
            .IsRequired();

        builder.Property(x => x.Description)
            .HasColumnName("description")
            .HasMaxLength(ParamDefinition.DescriptionMaxLength);

        builder.Ignore(x => x.AllowedValues);
        var allowedValuesProperty = builder.Property<List<object?>>("_allowedValues")
            .HasColumnName("allowed_values");
        allowedValuesProperty.HasConversion(HostJsonValueConverters.CreateObjectListConverter());
        allowedValuesProperty.Metadata.SetValueComparer(
            HostJsonValueConverters.CreateObjectListComparer());

        builder.Property(x => x.Status)
            .HasConversion<string>()
            .HasColumnName("status")
            .HasMaxLength(16)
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
    }
}
