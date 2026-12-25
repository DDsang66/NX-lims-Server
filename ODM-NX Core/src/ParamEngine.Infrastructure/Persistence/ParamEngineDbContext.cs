using Microsoft.EntityFrameworkCore;
using OdmNx.ParamEngine.Infrastructure.Persistence.Entities;

namespace OdmNx.ParamEngine.Infrastructure.Persistence;

/// <summary>
/// Independent module DbContext. It must not share the NX-lims DbContext or cross-database foreign keys.
/// Schema ownership is documented in database/schema-v1.sql.
/// </summary>
public sealed class ParamEngineDbContext : DbContext
{
    public const string DefaultSchema = "param_engine";

    /// <summary>
    /// 使用模块自己的连接配置创建 DbContext；不依赖 NX-lims 的 DbContext。
    /// </summary>
    public ParamEngineDbContext(DbContextOptions<ParamEngineDbContext> options)
        : base(options)
    {
    }

    public DbSet<RuleSetVersionRecord> RuleSetVersions => Set<RuleSetVersionRecord>();

    /// <summary>
    /// 配置独立 schema 与规则集快照表的映射；当前仅映射运行时最小读取路径。
    /// </summary>
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.HasDefaultSchema(DefaultSchema);

        modelBuilder.Entity<RuleSetVersionRecord>(entity =>
        {
            entity.ToTable("rule_set_versions");
            entity.HasKey(e => e.Id).HasName("pk_rule_set_versions");
            entity.Property(e => e.Id).HasColumnName("id");
            entity.Property(e => e.Version).HasColumnName("version").HasMaxLength(64).IsRequired();
            entity.Property(e => e.SchemaVersion).HasColumnName("schema_version").HasMaxLength(32).IsRequired();
            entity.Property(e => e.PayloadJson).HasColumnName("payload_json").IsRequired();
            entity.Property(e => e.IsActive).HasColumnName("is_active");
            entity.Property(e => e.PublishedAtUtc).HasColumnName("published_at_utc");
            entity.HasIndex(e => e.Version).IsUnique().HasDatabaseName("ux_rule_set_versions_version");
        });
    }
}
