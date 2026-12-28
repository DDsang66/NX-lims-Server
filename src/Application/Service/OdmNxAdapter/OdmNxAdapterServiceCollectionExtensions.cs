using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NX_lims_Softlines_Command_System.src.Application.Interface;

namespace NX_lims_Softlines_Command_System.src.Application.Service.OdmNxAdapter
{
    /// <summary>旧 Web 宿主 ODM-NX 适配器 DI 注册扩展。</summary>
    public static class OdmNxAdapterServiceCollectionExtensions
    {
        /// <summary>
        /// 注册旧端口、进程内传输适配器与旧业务求值路由。
        /// 路由模式由 <c>OdmNx:Evaluation:Mode</c> 配置（Legacy / Host / Shadow，默认 Legacy）。
        /// </summary>
        public static IServiceCollection AddOdmNxLegacyAdapter(
            this IServiceCollection services,
            IConfiguration? configuration = null)
        {
            ArgumentNullException.ThrowIfNull(services);
            services.TryAddScoped<IOdmNxEvaluationTransport, InProcessOdmNxEvaluationTransport>();
            services.TryAddScoped<IOdmNxEvaluationPort, OdmNxEvaluationAdapter>();
            if (configuration is not null)
                services.TryAddSingleton(configuration);
            services.TryAddScoped<IOdmNxCheckListEvaluationRouter, OdmNxCheckListEvaluationRouter>();
            return services;
        }
    }
}
