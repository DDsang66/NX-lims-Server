using Microsoft.EntityFrameworkCore;
using OdmNx.Host.Application.Interfaces;
using OdmNx.Host.Domain.Primitives;

namespace OdmNx.Host.Infrastructure.Persistence;

/// <summary>
/// 宿主新库 DbContext 基类/容器：独立 schema、UTC 约定、保存时自动填充审计字段。
/// 具体聚合的 DbSet 与 IEntityTypeConfiguration 由后续阶段按聚合逐步加入本程序集。
/// </summary>
public class HostDbContext : DbContext
{
    /// <summary>宿主新库默认 schema 名。</summary>
    public const string DefaultSchema = "odm_nx_host";

    private readonly IClock _clock;

    /// <summary>
    /// 创建宿主 DbContext；注入时钟用于审计时间填充。
    /// </summary>
    public HostDbContext(DbContextOptions<HostDbContext> options, IClock clock)
        : base(options)
    {
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
    }

    /// <summary>
    /// 配置默认 schema 并加载本程序集内的全部实体配置。
    /// </summary>
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.HasDefaultSchema(DefaultSchema);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(HostDbContext).Assembly);
    }

    /// <summary>
    /// 同步保存前自动填充可审计实体的创建/更新字段。
    /// </summary>
    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        ApplyAuditInfo();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    /// <summary>
    /// 异步保存前自动填充可审计实体的创建/更新字段。
    /// </summary>
    public override Task<int> SaveChangesAsync(
        bool acceptAllChangesOnSuccess,
        CancellationToken cancellationToken = default)
    {
        ApplyAuditInfo();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    /// <summary>
    /// 遍历变更跟踪器，对新增/修改的 <see cref="IAuditableEntity"/> 填充 UTC 审计时间。
    /// </summary>
    private void ApplyAuditInfo()
    {
        var now = _clock.UtcNow;
        foreach (var entry in ChangeTracker.Entries<IAuditableEntity>())
        {
            if (entry.State == EntityState.Added)
                entry.Entity.MarkCreated(now, null);
            else if (entry.State == EntityState.Modified)
                entry.Entity.MarkUpdated(now, null);
        }
    }
}
