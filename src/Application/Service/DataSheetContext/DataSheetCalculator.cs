using NX_lims_Softlines_Command_System.src.Application.Contract.DTOs.DataSheetConetxt;
using NX_lims_Softlines_Command_System.src.Application.Interface;
using NX_lims_Softlines_Command_System.src.Domain.Contract.Repository;
using NX_lims_Softlines_Command_System.src.Domain.Share.DependencyInject;
using Template = NX_lims_Softlines_Command_System.src.Domain.Aggregeates.TemplateContext.Template;

namespace NX_lims_Softlines_Command_System.src.Application.Service.DataSheetContext
{
    /// <summary>
    /// 数据单自动计算编排入口：
    /// 1. 根据 context.TemplateUrl 查模板（可选）；
    /// 2. 通过策略解析器选出计算方案；
    /// 3. 委托策略执行具体计算。
    ///
    /// 具体计算方案实现见 Calculations/ 目录；纯业务计算规则放 Domain，docx 读写放 Infrastructure。
    /// </summary>
    public class DataSheetCalculator : IDataSheetCalculator, IScopedDependency
    {
        private readonly ITemplateRepository _templateRepository;
        private readonly IDataSheetCalculationStrategyResolver _strategyResolver;
        private readonly ILogger<DataSheetCalculator> _logger;

        public DataSheetCalculator(
            ITemplateRepository templateRepository,
            IDataSheetCalculationStrategyResolver strategyResolver,
            ILogger<DataSheetCalculator> logger)
        {
            _templateRepository = templateRepository;
            _strategyResolver = strategyResolver;
            _logger = logger;
        }

        /// <inheritdoc />
        public async Task CalculateAsync(
            string filePath,
            DataSheetCalculationContext context,
            CancellationToken ct)
        {
            var template = ResolveTemplate(context);

            var strategy = _strategyResolver.Resolve(context, template);

            _logger.LogInformation(
                "数据单计算方案命中: datasheetId={DataSheetId}, testItemId={TestItemId}, templateUrl={TemplateUrl}, strategy={Strategy}",
                context.DataSheetId, context.TestItemId, context.TemplateUrl, strategy.Mode);

            await strategy.CalculateAsync(filePath, context, template, ct);
        }

        private Template? ResolveTemplate(DataSheetCalculationContext context)
        {
            if (string.IsNullOrWhiteSpace(context.TemplateUrl))
                return null;

            var template = _templateRepository.FindByUrl(context.TemplateUrl);
            if (template == null)
            {
                _logger.LogWarning(
                    "按模板 URL 未查到模板记录: datasheetId={DataSheetId}, templateUrl={TemplateUrl}",
                    context.DataSheetId, context.TemplateUrl);
            }

            return template;
        }
    }
}
