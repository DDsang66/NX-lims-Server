using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OdmNx.Host.Application.Interfaces;
using OdmNx.Host.Infrastructure.Persistence;
using OdmNx.Host.Infrastructure.Providers;
using OdmNx.Host.Infrastructure.Repositories;
using OdmNx.Host.Infrastructure.Time;
using OdmNx.ParamEngine.Core.Ports;

namespace OdmNx.Host.Infrastructure.Extensions;

/// <summary>
/// 宿主基础设施层服务注册扩展。
/// </summary>
public static class HostInfrastructureServiceCollectionExtensions
{
    /// <summary>
    /// 注册宿主新库 DbContext、时钟与工作单元；连接串由宿主组合根传入（新独立数据库）。
    /// </summary>
    public static IServiceCollection AddHostInfrastructure(
        this IServiceCollection services,
        string connectionString)
    {
        ArgumentNullException.ThrowIfNull(services);
        if (string.IsNullOrWhiteSpace(connectionString))
            throw new ArgumentException("Host database connection string must not be empty.", nameof(connectionString));

        services.TryAddSingleton<IClock, SystemClock>();
        services.AddDbContext<HostDbContext>(options =>
            options.UseSqlServer(connectionString, sql =>
                sql.MigrationsAssembly(typeof(HostDbContext).Assembly.GetName().Name)));
        services.TryAddScoped<IUnitOfWork, HostUnitOfWork>();
        services.TryAddScoped<IParamDefinitionRepository, ParamDefinitionRepository>();
        services.TryAddScoped<ITestItemRepository, TestItemRepository>();
        services.TryAddScoped<IStandardRepository, StandardRepository>();
        services.TryAddScoped<IStandardFamilyRepository, StandardFamilyRepository>();
        services.TryAddScoped<IProcedureProfileRepository, ProcedureProfileRepository>();
        services.TryAddScoped<ICapabilityProviderCatalog, CapabilityProviderCatalog>();
        services.TryAddScoped<IBuyerRepository, BuyerRepository>();
        services.TryAddScoped<IRuleSetPublicationRepository, RuleSetPublicationRepository>();
        services.TryAddScoped<IRuleSetAuthoringDocumentRepository, RuleSetAuthoringDocumentRepository>();
        services.TryAddScoped<ITestItemStandardBindingRepository, TestItemStandardBindingRepository>();
        services.TryAddScoped<IRequirementPolicyRepository, RequirementPolicyRepository>();
        services.TryAddScoped<IApplicabilityPolicyRepository, ApplicabilityPolicyRepository>();
        services.TryAddScoped<IParamRuleSetProvider, ScopedRuleSetProvider>();
        services.TryAddScoped<IEvaluationReplayRuntime, ReplayEvaluationRuntime>();
        services.TryAddScoped<IEvaluationRunStore, EvaluationRunStore>();

        return services;
    }
}
