using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using OdmNx.Host.Domain.Aggregates.Buyers;
using OdmNx.Host.Domain.ValueObjects;

namespace OdmNx.Host.Infrastructure.Persistence.Configurations;

/// <summary>
/// Buyer 聚合及其 owned 套餐/套餐行/买家策略表 EF 映射配置。
/// </summary>
public sealed class BuyerConfiguration : IEntityTypeConfiguration<Buyer>
{
    /// <summary>配置 buyers、buyer_packages、buyer_package_lines、buyer_manual_policies 表。</summary>
    public void Configure(EntityTypeBuilder<Buyer> builder)
    {
        builder.ToTable("buyers");

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id)
            .HasConversion(
                id => id.Value,
                value => BuyerId.Create(value))
            .HasColumnName("buyer_id")
            .HasMaxLength(BuyerId.MaxLength)
            .ValueGeneratedNever();

        builder.Property(x => x.Name)
            .HasColumnName("name")
            .HasMaxLength(256)
            .IsRequired();

        builder.Property(x => x.Description)
            .HasColumnName("description")
            .HasMaxLength(2000);

        builder.Property(x => x.Status)
            .HasConversion<string>()
            .HasColumnName("status")
            .HasMaxLength(32)
            .IsRequired();

        builder.Property(x => x.DefaultPackageSelectionPolicy)
            .HasConversion<string>()
            .HasColumnName("default_package_selection_policy")
            .HasMaxLength(32)
            .IsRequired();

        ConfigureAudit(builder);

        builder.OwnsMany(x => x.Packages, package =>
        {
            package.ToTable("buyer_packages");
            package.WithOwner().HasForeignKey("buyer_id");
            package.HasKey(x => x.Id);

            package.Property(x => x.Id)
                .HasColumnName("id")
                .ValueGeneratedNever();

            package.Property(x => x.PackageId)
                .HasConversion(
                    id => id.Value,
                    value => BuyerPackageId.Create(value))
                .HasColumnName("package_id")
                .HasMaxLength(BuyerPackageId.MaxLength)
                .IsRequired();

            package.Property(x => x.MenuName)
                .HasColumnName("menu_name")
                .HasMaxLength(256);

            package.Property(x => x.PackageCode)
                .HasColumnName("package_code")
                .HasMaxLength(64);

            package.Property(x => x.Version)
                .HasColumnName("version")
                .HasMaxLength(64)
                .IsRequired();

            package.Property(x => x.Status)
                .HasConversion<string>()
                .HasColumnName("status")
                .HasMaxLength(32)
                .IsRequired();

            package.HasIndex("buyer_id", nameof(BuyerPackage.PackageId))
                .HasDatabaseName("UX_buyer_packages_buyer_package_id")
                .IsUnique();

            package.OwnsMany(x => x.Lines, line =>
            {
                line.ToTable("buyer_package_lines");
                line.WithOwner().HasForeignKey("buyer_package_id");
                line.HasKey(x => x.Id);

                line.Property(x => x.Id)
                    .HasColumnName("id")
                    .ValueGeneratedNever();

                line.Property(x => x.LineId)
                    .HasConversion(
                        id => id.Value,
                        value => BuyerPackageLineId.Create(value))
                    .HasColumnName("line_id")
                    .HasMaxLength(BuyerPackageLineId.MaxLength)
                    .IsRequired();

                line.Property(x => x.TestItemId)
                    .HasConversion(NullableTestItemIdConverter())
                    .HasColumnName("test_item_id")
                    .HasMaxLength(TestItemId.MaxLength);

                line.Property(x => x.StandardFamilyId)
                    .HasConversion(NullableStandardFamilyIdConverter())
                    .HasColumnName("standard_family_id")
                    .HasMaxLength(StandardFamilyId.MaxLength);

                line.Property(x => x.StandardId)
                    .HasConversion(NullableStandardIdConverter())
                    .HasColumnName("standard_id")
                    .HasMaxLength(StandardId.MaxLength);

                line.Property(x => x.RuleSetRef)
                    .HasColumnName("rule_set_ref")
                    .HasMaxLength(128);

                line.Property(x => x.Priority)
                    .HasColumnName("priority");

                line.Property(x => x.IsDefault)
                    .HasColumnName("is_default")
                    .IsRequired();

                line.Property(x => x.Description)
                    .HasColumnName("description")
                    .HasMaxLength(2000);

                line.Ignore(x => x.CapabilityBindings);
                line.Property<List<CapabilityProviderBinding>>("_capabilityBindings")
                    .HasColumnName("capability_bindings")
                    .HasJsonConversion();

                line.HasIndex("buyer_package_id", nameof(PackageItemLine.LineId))
                    .HasDatabaseName("UX_buyer_package_lines_package_line_id")
                    .IsUnique();
            });
        });

        builder.OwnsMany(x => x.ManualPolicies, policy =>
        {
            policy.ToTable("buyer_manual_policies");
            policy.WithOwner().HasForeignKey("buyer_id");
            policy.HasKey(x => x.Id);

            policy.Property(x => x.Id)
                .HasColumnName("id")
                .ValueGeneratedNever();

            policy.Property(x => x.PolicyKey)
                .HasColumnName("policy_key")
                .HasMaxLength(64)
                .IsRequired();

            policy.Property(x => x.PolicyType)
                .HasConversion<string>()
                .HasColumnName("policy_type")
                .HasMaxLength(32)
                .IsRequired();

            policy.Property(x => x.RuleSetRef)
                .HasColumnName("rule_set_ref")
                .HasMaxLength(128)
                .IsRequired();

            policy.Property(x => x.TargetScope)
                .HasColumnName("target_scope")
                .HasMaxLength(128);

            policy.Ignore(x => x.TargetParameters);
            policy.Property<List<string>>("_targetParameters")
                .HasColumnName("target_parameters")
                .HasJsonConversion();

            policy.Property(x => x.IsEnabled)
                .HasColumnName("is_enabled")
                .IsRequired();

            policy.HasIndex("buyer_id", nameof(BuyerManualPolicy.PolicyKey))
                .HasDatabaseName("UX_buyer_manual_policies_buyer_policy_key")
                .IsUnique();
        });
    }

    /// <summary>配置买家审计字段与并发令牌。</summary>
    private static void ConfigureAudit(EntityTypeBuilder<Buyer> builder)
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

    private static ValueConverter<TestItemId?, string?> NullableTestItemIdConverter()
        => new(
            id => id == null ? null : id.Value,
            value => string.IsNullOrWhiteSpace(value) ? null : TestItemId.Create(value));

    private static ValueConverter<StandardFamilyId?, string?> NullableStandardFamilyIdConverter()
        => new(
            id => id == null ? null : id.Value,
            value => string.IsNullOrWhiteSpace(value) ? null : StandardFamilyId.Create(value));

    private static ValueConverter<StandardId?, string?> NullableStandardIdConverter()
        => new(
            id => id == null ? null : id.Value,
            value => string.IsNullOrWhiteSpace(value) ? null : StandardId.Create(value));
}
