using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OdmNx.Host.Infrastructure.Persistence.Entities;

namespace OdmNx.Host.Infrastructure.Persistence.Configurations;

/// <summary>中性运行记录表 evaluation_runs EF 映射配置。</summary>
public sealed class EvaluationRunConfiguration : IEntityTypeConfiguration<EvaluationRunEntity>
{
    /// <summary>配置表、主键、查询索引与字段长度。</summary>
    public void Configure(EntityTypeBuilder<EvaluationRunEntity> builder)
    {
        builder.ToTable("evaluation_runs");

        builder.HasKey(x => x.RunId);
        builder.Property(x => x.RunId)
            .HasColumnName("run_id")
            .ValueGeneratedNever();

        builder.Property(x => x.TestItemId)
            .HasColumnName("test_item_id")
            .HasMaxLength(64)
            .IsRequired();

        builder.Property(x => x.BuyerId)
            .HasColumnName("buyer_id")
            .HasMaxLength(64);

        builder.Property(x => x.StandardIdsJson)
            .HasColumnName("standard_ids_json")
            .IsRequired();

        builder.Property(x => x.Outcome)
            .HasConversion<string>()
            .HasColumnName("outcome")
            .HasMaxLength(32)
            .IsRequired();

        builder.Property(x => x.ValidationStatus)
            .HasConversion<string>()
            .HasColumnName("validation_status")
            .HasMaxLength(32)
            .IsRequired();

        builder.Property(x => x.RequiresManualReview)
            .HasColumnName("requires_manual_review")
            .IsRequired();

        builder.Property(x => x.ExternalReference)
            .HasColumnName("external_reference")
            .HasMaxLength(256);

        builder.Property(x => x.RecordVersion)
            .HasColumnName("record_version")
            .HasMaxLength(32)
            .IsRequired();

        builder.Property(x => x.RequestJson)
            .HasColumnName("request_json")
            .IsRequired();

        builder.Property(x => x.ResultJson)
            .HasColumnName("result_json")
            .IsRequired();

        builder.Property(x => x.TraceTruncated)
            .HasColumnName("trace_truncated")
            .IsRequired();

        builder.Property(x => x.EvaluatedAtUtc)
            .HasColumnName("evaluated_at_utc")
            .HasUtcConversion()
            .IsRequired();

        builder.Property(x => x.StoredAtUtc)
            .HasColumnName("stored_at_utc")
            .HasUtcConversion()
            .IsRequired();

        builder.HasIndex(x => x.TestItemId)
            .HasDatabaseName("IX_evaluation_runs_test_item_id");
        builder.HasIndex(x => x.BuyerId)
            .HasDatabaseName("IX_evaluation_runs_buyer_id");
        builder.HasIndex(x => x.ExternalReference)
            .HasDatabaseName("IX_evaluation_runs_external_reference");
        builder.HasIndex(x => x.EvaluatedAtUtc)
            .HasDatabaseName("IX_evaluation_runs_evaluated_at_utc");
        builder.HasIndex(x => new { x.ValidationStatus, x.RequiresManualReview })
            .HasDatabaseName("IX_evaluation_runs_validation_review");
    }
}
