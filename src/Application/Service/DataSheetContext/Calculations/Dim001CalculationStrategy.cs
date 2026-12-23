using NX_lims_Softlines_Command_System.src.Application.Contract;
using NX_lims_Softlines_Command_System.src.Application.Contract.DTOs.DataSheetConetxt;
using NX_lims_Softlines_Command_System.src.Application.Interface;
using NX_lims_Softlines_Command_System.src.Domain.Services.DataSheetContext;
using NX_lims_Softlines_Command_System.src.Domain.Share.DependencyInject;
using Template = NX_lims_Softlines_Command_System.src.Domain.Aggregeates.TemplateContext.Template;

namespace NX_lims_Softlines_Command_System.src.Application.Service.DataSheetContext.Calculations
{
    /// <summary>
    /// DIM_001（Dimensional Stability to Washing）数据单计算方案。
    /// 优先按模板配置的 calculation_mode 命中；模板未配置时按 TestItemId 兜底。
    /// </summary>
    public class Dim001CalculationStrategy : IDataSheetCalculationStrategy, IScopedDependency
    {
        private readonly IDim001DocxAdapter _docxAdapter;
        private readonly Dim001CalculationDomainService _domainService;

        public Dim001CalculationStrategy(
            IDim001DocxAdapter docxAdapter,
            Dim001CalculationDomainService domainService)
        {
            _docxAdapter = docxAdapter ?? throw new ArgumentNullException(nameof(docxAdapter));
            _domainService = domainService ?? throw new ArgumentNullException(nameof(domainService));
        }

        public string Mode => DataSheetCalculationModes.Dim001;

        public int Priority => 100;

        public bool CanHandle(DataSheetCalculationContext context, Template? template)
        {
            if (context == null) return false;

            var configuredMode = template?.CalculationMode;
            if (!string.IsNullOrWhiteSpace(configuredMode))
            {
                return string.Equals(
                    configuredMode.Trim(),
                    DataSheetCalculationModes.Dim001,
                    StringComparison.OrdinalIgnoreCase);
            }

            // 模板尚未配置计算模式时的兼容兜底
            return string.Equals(
                context.TestItemId,
                DataSheetCalculationModes.Dim001,
                StringComparison.OrdinalIgnoreCase);
        }

        public Task CalculateAsync(
            string filePath,
            DataSheetCalculationContext context,
            Template? template,
            CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();

            var inputs = _docxAdapter.ReadInputs(filePath, ct);
            var results = inputs.Select(_domainService.Calculate).ToList();
            _docxAdapter.WriteResults(filePath, results, ct);

            return Task.CompletedTask;
        }
    }
}
