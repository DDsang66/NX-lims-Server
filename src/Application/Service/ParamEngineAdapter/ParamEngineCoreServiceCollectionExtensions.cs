using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OdmNx.ParamEngine.Application.Contracts;
using OdmNx.ParamEngine.Application.Evaluation;
using OdmNx.ParamEngine.Core.Abstractions;
using OdmNx.ParamEngine.Core.Expressions;
using OdmNx.ParamEngine.Core.Ports;
using OdmNx.ParamEngine.Core.Validation;
using OdmNx.ParamEngine.Infrastructure.Adapters;

namespace NX_lims_Softlines_Command_System.src.Application.Service.ParamEngineAdapter
{
    /// <summary>
    /// 宿主侧 ODM-NX Core 服务注册扩展。
    /// 宿主可先注册自己的 <see cref="IParamRuleSetProvider"/>（例如数据库快照 provider），
    /// 未注册时默认使用配置 <c>ParamEngine:RuleSetPath</c> 指向的 JSON 文件 provider。
    /// </summary>
    public static class ParamEngineCoreServiceCollectionExtensions
    {
        /// <summary>
        /// 注册核心求值器、静态校验器、遥测桥、规则集 provider 与 <see cref="IParamEngineRuntime"/>；
        /// 全部使用 TryAdd，允许宿主在调用本方法前后覆盖任意实现。
        /// </summary>
        public static IServiceCollection AddParamEngineCoreAdapter(
            this IServiceCollection services,
            IConfiguration configuration)
        {
            ArgumentNullException.ThrowIfNull(services);
            ArgumentNullException.ThrowIfNull(configuration);

            var configuredPath = configuration["ParamEngine:RuleSetPath"];

            services.TryAddSingleton<IConditionEvaluator, ConditionEvaluator>();
            services.TryAddSingleton<RuleSetValidator>(_ => RuleSetValidator.Default);
            services.TryAddSingleton<IParamEngineTelemetry, HostLoggerParamEngineTelemetry>();
            services.TryAddSingleton<IParamRuleSetProvider>(_ =>
            {
                var path = string.IsNullOrWhiteSpace(configuredPath)
                    ? Path.Combine(AppContext.BaseDirectory, "param-engine", "ruleset.v1.json")
                    : configuredPath;
                return new JsonFileRuleSetProvider(path);
            });
            services.TryAddSingleton<IParamEngineRuntime, ParamEngineRuntime>();

            return services;
        }
    }
}
