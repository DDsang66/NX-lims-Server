using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using OdmNx.Host.Domain.Aggregates.Bindings;
using OdmNx.Host.Domain.Aggregates.TestItems;
using OdmNx.Host.Domain.Enums;
using OdmNx.Host.Domain.ValueObjects;
using OdmNx.Host.Infrastructure.Persistence.Converters;

namespace OdmNx.Host.Infrastructure.Persistence.Configurations;

/// <summary>测试项-标准绑定表与 owned 额外需求表 EF 映射配置。</summary>
public sealed class TestItemStandardBindingConfiguration : IEntityTypeConfiguration<TestItemStandardBinding>
{
    /// <summary>配置 test_item_standard_bindings 表及 owned 额外参数需求表。</summary>
    public void Configure(EntityTypeBuilder<TestItemStandardBinding> builder)
    {
        builder.ToTable("test_item_standard_bindings");

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();

        builder.Property(x => x.TestItemId)
            .HasConversion(
                id => id.Value,
                value => TestItemId.Create(value))
            .HasColumnName("test_item_id")
            .HasMaxLength(TestItemId.MaxLength)
            .IsRequired();

        var standardConverter = new ValueConverter<StandardId?, string?>(
            id => id == null ? null : id.Value,
            value => string.IsNullOrWhiteSpace(value) ? null : StandardId.Create(value));
        builder.Property(x => x.StandardId)
            .HasConversion(standardConverter)
            .HasColumnName("standard_id")
            .HasMaxLength(StandardId.MaxLength);

        var familyConverter = new ValueConverter<StandardFamilyId?, string?>(
            id => id == null ? null : id.Value,
            value => string.IsNullOrWhiteSpace(value) ? null : StandardFamilyId.Create(value));
        builder.Property(x => x.StandardFamilyId)
            .HasConversion(familyConverter)
            .HasColumnName("standard_family_id")
            .HasMaxLength(StandardFamilyId.MaxLength);

        builder.Property(x => x.SupplementRuleSetRef)
            .HasColumnName("supplement_rule_set_ref")
            .HasMaxLength(TestItemStandardBinding.RefMaxLength);

        builder.Property(x => x.ProducerPreference)
            .HasColumnName("producer_preference")
            .HasMaxLength(TestItemStandardBinding.RefMaxLength);

        builder.Property(x => x.Priority)
            .HasColumnName("priority");

        builder.Property(x => x.Status)
            .HasConversion<string>()
            .HasColumnName("status")
            .HasMaxLength(32)
            .IsRequired();

        builder.Property(x => x.EffectiveDateUtc)
            .HasColumnName("effective_date_utc")
            .HasUtcConversion();

        builder.Ignore(x => x.CapabilityBindings);
        builder.Property<List<CapabilityProviderBinding>>("_capabilityBindings")
            .HasColumnName("capability_bindings")
            .HasJsonConversion();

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

        builder.OwnsMany(x => x.ExtraParameterRequirements, requirement =>
        {
            requirement.ToTable("test_item_standard_binding_requirements");
            requirement.WithOwner().HasForeignKey("binding_id");
            requirement.HasKey(x => x.Id);

            requirement.Property(x => x.Id)
                .HasColumnName("id")
                .ValueGeneratedNever();

            requirement.Property(x => x.ParamName)
                .HasColumnName("param_name")
                .HasMaxLength(ParamDefinitionId.MaxLength)
                .IsRequired();

            requirement.Property(x => x.IsRequired)
                .HasColumnName("is_required")
                .IsRequired();

            requirement.Property(x => x.MissingPolicy)
                .HasConversion<string>()
                .HasColumnName("missing_policy")
                .HasMaxLength(32)
                .IsRequired();

            var defaultValueProperty = requirement.Property(x => x.DefaultValue)
                .HasColumnName("default_value");
            defaultValueProperty.HasConversion(HostJsonValueConverters.CreateAnyConverter());
            defaultValueProperty.Metadata.SetValueComparer(HostJsonValueConverters.CreateAnyComparer());

            requirement.Property(x => x.SourcePreference)
                .HasColumnName("source_preference")
                .HasMaxLength(TestItemParameterRequirement.SourcePreferenceMaxLength);

            requirement.Property(x => x.IsSealed)
                .HasColumnName("is_sealed")
                .IsRequired();

            requirement.Property(x => x.IsEligibleAsCondition)
                .HasColumnName("is_eligible_as_condition")
                .IsRequired();

            requirement.Ignore(x => x.SourcePrecedence);
            requirement.Property<List<ParameterSourceKind>>("_sourcePrecedence")
                .HasColumnName("source_precedence")
                .HasJsonConversion();

            requirement.HasIndex("binding_id", nameof(TestItemParameterRequirement.ParamName))
                .HasDatabaseName("UX_binding_requirements_binding_param_name")
                .IsUnique();

            requirement.HasIndex(x => x.ParamName)
                .HasDatabaseName("IX_binding_requirements_param_name");
        });

        builder.HasIndex(x => x.TestItemId)
            .HasDatabaseName("IX_test_item_standard_bindings_test_item_id");
    }
}
