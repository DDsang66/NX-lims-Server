using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OdmNx.Host.Application.Contracts;
using OdmNx.Host.Application.Interfaces;
using OdmNx.Host.Application.Orchestration;
using OdmNx.Host.Application.Services;
using OdmNx.Host.Authoring.Compilers;
using OdmNx.Host.Authoring.Preview;
using OdmNx.ParamEngine.Application.Contracts;
using OdmNx.ParamEngine.Application.Evaluation;
using OdmNx.ParamEngine.Core.Expressions;

namespace OdmNx.Host.Application.Extensions;

/// <summary>
/// 宿主应用层服务注册扩展。
/// </summary>
public static class HostApplicationServiceCollectionExtensions
{
    /// <summary>
    /// 注册宿主应用层用例服务；仓储/基础设施实现由 Infrastructure/组合根注册。
    /// </summary>
    public static IServiceCollection AddHostApplicationServices(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddScoped<IParamDefinitionService, ParamDefinitionService>();
        services.TryAddScoped<ITestItemService, TestItemService>();
        services.TryAddScoped<IStandardService, StandardService>();
        services.TryAddScoped<IStandardFamilyService, StandardFamilyService>();
        services.TryAddScoped<IProcedureProfileService, ProcedureProfileService>();
        services.TryAddScoped<IBuyerService, BuyerService>();
        services.TryAddScoped<IRuleSetPublicationService, RuleSetPublicationService>();
        services.TryAddScoped<ITestItemStandardBindingService, TestItemStandardBindingService>();
        services.TryAddScoped<IRequirementPolicyService, RequirementPolicyService>();
        services.TryAddScoped<IApplicabilityPolicyService, ApplicabilityPolicyService>();

        services.TryAddSingleton<IConditionEvaluator, ConditionEvaluator>();
        services.TryAddScoped<IParamEngineRuntime, ParamEngineRuntime>();
        services.TryAddScoped<IPackageSelectionResolver, PackageSelectionResolver>();
        services.TryAddScoped<IApplicabilityResolver, ApplicabilityResolver>();
        services.TryAddScoped<IEvaluationPlanResolver, EvaluationPlanResolver>();
        services.TryAddScoped<IEvaluationOrchestrator, EvaluationOrchestrator>();
        services.TryAddScoped<IEvaluationInputContractService, EvaluationInputContractService>();
        services.TryAddScoped<IRuntimeInputContractService, RuntimeInputContractService>();
        services.TryAddScoped<IConfigurationImportService, ConfigurationImportService>();
        services.TryAddScoped<IConfigurationExportService, ConfigurationExportService>();
        services.TryAddScoped<IConfigurationReferenceQueryService, ConfigurationReferenceQueryService>();
        services.TryAddScoped<IShadowComparisonService, ShadowComparisonService>();
        services.TryAddSingleton(new EvaluationRunPersistenceOptions());
        services.TryAddScoped<IEvaluationRunService, EvaluationRunService>();
        services.TryAddScoped<IParameterCatalogUsageService, ParameterCatalogUsageService>();
        services.TryAddScoped<IApplicabilityOverrideAuthorizer, CallerAssertionApplicabilityOverrideAuthorizer>();
        services.TryAddSingleton(new EvaluationBatchOptions());
        services.TryAddScoped<IEvaluationBatchService, EvaluationBatchService>();
        services.TryAddSingleton<IRuleAuthoringCompiler, RuleAuthoringCompiler>();
        services.TryAddSingleton<IConditionAuthoringCompiler, ConditionAuthoringCompiler>();
        services.TryAddSingleton<IRuleAuthoringPreviewRunner, RuleAuthoringPreviewRunner>();
        services.TryAddScoped<IRuleAuthoringApplicationService, RuleAuthoringApplicationService>();
        services.TryAddScoped<IConditionAuthoringApplicationService, ConditionAuthoringApplicationService>();
        return services;
    }
}
