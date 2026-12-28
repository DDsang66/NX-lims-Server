using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using OdmNx.Host.Infrastructure.Time;

namespace OdmNx.Host.Infrastructure.Persistence;

/// <summary>
/// EF Core 设计时 DbContext 工厂，供后续 dotnet ef migrations 命令使用。
/// 连接串优先读取环境变量 <c>ODM_NX_HOST_CONNECTION</c>，否则回退到本机 LocalDB 默认库。
/// </summary>
public sealed class HostDbContextDesignTimeFactory : IDesignTimeDbContextFactory<HostDbContext>
{
    /// <summary>用于设计时连接的环境变量名。</summary>
    public const string ConnectionVariable = "ODM_NX_HOST_CONNECTION";

    private const string DefaultConnectionString =
        "Server=(localdb)\\MSSQLLocalDB;Database=OdmNxHost;Trusted_Connection=True;TrustServerCertificate=True";

    /// <summary>
    /// 创建设计时使用的 <see cref="HostDbContext"/> 实例。
    /// </summary>
    public HostDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable(ConnectionVariable);
        if (string.IsNullOrWhiteSpace(connectionString))
            connectionString = DefaultConnectionString;

        var options = new DbContextOptionsBuilder<HostDbContext>()
            .UseSqlServer(connectionString, sql =>
                sql.MigrationsAssembly(typeof(HostDbContext).Assembly.GetName().Name))
            .Options;

        return new HostDbContext(options, new SystemClock());
    }
}
