using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OdmNx.Host.Domain.Aggregates.TestItems;
using OdmNx.Host.Domain.Enums;
using OdmNx.Host.Domain.ValueObjects;
using OdmNx.Host.Infrastructure.Persistence.Converters;

namespace OdmNx.Host.Infrastructure.Persistence.Configurations;

/// <summary>
/// 测试项 test_items 及其需求组、参数需求表的 EF 映射配置。
/// </summary>
public sealed class TestItemConfiguration : IEntityTypeConfiguration<TestItem>
{
    /// <summary>配置测试项聚合表、owned 需求组/需求项与字段约束。</summary>
    public void Configure(EntityTypeBuilder<TestItem> builder)
    {
        builder.ToTable("test_items");

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id)
            .HasConversion(
                id => id.Value,
                value => TestItemId.Create(value))
            .HasColumnName("test_item_id")
            .HasMaxLength(TestItemId.MaxLength)
            .ValueGeneratedNever();

        builder.Property(x => x.NameEn)
            .HasColumnName("name_en")
            .HasMaxLength(TestItem.NameMaxLength)
            .IsRequired();

        builder.Property(x => x.NameChn)
            .HasColumnName("name_chn")
            .HasMaxLength(TestItem.NameMaxLength)
            .IsRequired();

        builder.Property(x => x.Description)
            .HasColumnName("description")
            .HasMaxLength(TestItem.DescriptionMaxLength);

        builder.Property(x => x.Group)
            .HasConversion<string>()
            .HasColumnName("test_group")
            .HasMaxLength(32)
            .IsRequired();

        builder.Property(x => x.IsFeasible)
            .HasColumnName("is_feasible")
            .IsRequired();

        builder.Property(x => x.Status)
            .HasConversion<string>()
            .HasColumnName("status")
            .HasMaxLength(32)
            .IsRequired();

        ConfigureAudit(builder);

        builder.OwnsMany(x => x.RequirementGroups, group =>
        {
            group.ToTable("test_item_requirement_groups");
            group.WithOwner().HasForeignKey("test_item_id");
            group.HasKey(x => x.Id);

            group.Property(x => x.Id)
                .HasColumnName("id")
                .ValueGeneratedNever();

            group.Property(x => x.GroupKey)
                .HasColumnName("group_key")
                .HasMaxLength(RequirementGroup.GroupKeyMaxLength)
                .IsRequired();

            group.Property(x => x.DisplayName)
                .HasColumnName("display_name")
                .HasMaxLength(RequirementGroup.DisplayNameMaxLength);

            group.Property(x => x.Role)
                .HasConversion<string>()
                .HasColumnName("role")
                .HasMaxLength(32)
                .IsRequired();

            group.Property(x => x.ActivationConditionJson)
                .HasColumnName("activation_condition_json")
                .HasMaxLength(RequirementGroup.ActivationConditionMaxLength);

            group.Ignore(x => x.RequiredCapabilities);
            group.Property<List<string>>("_requiredCapabilities")
                .HasColumnName("required_capabilities")
                .HasJsonConversion();

            group.HasIndex("test_item_id", nameof(RequirementGroup.GroupKey))
                .HasDatabaseName("UX_test_item_requirement_groups_test_item_group_key")
                .IsUnique();

            group.OwnsMany(x => x.Requirements, requirement =>
            {
                requirement.ToTable("test_item_parameter_requirements");
                requirement.WithOwner().HasForeignKey("requirement_group_id");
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

                requirement.HasIndex("requirement_group_id", nameof(TestItemParameterRequirement.ParamName))
                    .HasDatabaseName("UX_test_item_parameter_requirements_group_param_name")
                    .IsUnique();

                requirement.HasIndex(x => x.ParamName)
                    .HasDatabaseName("IX_test_item_parameter_requirements_param_name");
            });
        });
    }

    /// <summary>配置测试项审计字段与并发令牌。</summary>
    private static void ConfigureAudit(EntityTypeBuilder<TestItem> builder)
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
