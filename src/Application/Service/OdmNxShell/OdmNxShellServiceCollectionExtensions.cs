using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NX_lims_Softlines_Command_System.src.Application.Interface;
using NX_lims_Softlines_Command_System.src.Application.Service.OdmNxShell.Configuration;
using NX_lims_Softlines_Command_System.src.Application.Service.OdmNxShell.Demo;
using NX_lims_Softlines_Command_System.src.Application.Service.OdmNxShell.Migration;
using NX_lims_Softlines_Command_System.src.Application.Service.OdmNxShell.Runs;
using NX_lims_Softlines_Command_System.src.Application.Service.OdmNxShell.Shadow;

namespace NX_lims_Softlines_Command_System.src.Application.Service.OdmNxShell
{
    /// <summary>旧 Web 宿主 ODM-NX Shell 链路 DI 注册扩展。</summary>
    public static class OdmNxShellServiceCollectionExtensions
    {
        /// <summary>注册旧库 → Host 新库的配置迁移 Shell 服务（Host 服务由 AddHostApplicationServices/Infrastructure 提供）。</summary>
        public static IServiceCollection AddOdmNxLegacyShell(this IServiceCollection services)
        {
            ArgumentNullException.ThrowIfNull(services);
            services.TryAddScoped<LegacyToHostConfigurationMapper>();
            services.TryAddScoped<IOdmNxLegacyMigrationService, OdmNxLegacyMigrationService>();
            services.TryAddScoped<IOdmNxCatalogConfigPort, OdmNxCatalogConfigAdapter>();
            services.TryAddScoped<IOdmNxRuleConfigPort, OdmNxRuleConfigAdapter>();
            services.TryAddScoped<IOdmNxPolicyConfigPort, OdmNxPolicyConfigAdapter>();
            services.TryAddScoped<IOdmNxEvaluationRunPort, OdmNxEvaluationRunAdapter>();
            services.TryAddScoped<IOdmNxDemoSeedService, OdmNxDemoSeedService>();
            services.TryAddScoped<IOdmNxConfigurationQueryPort, OdmNxConfigurationQueryAdapter>();
            services.TryAddScoped<IOdmNxShadowComparisonPort, OdmNxShadowComparisonAdapter>();
            return services;
        }
    }
}
