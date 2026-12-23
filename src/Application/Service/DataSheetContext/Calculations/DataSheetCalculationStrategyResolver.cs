using NX_lims_Softlines_Command_System.src.Application.Contract.DTOs.DataSheetConetxt;
using NX_lims_Softlines_Command_System.src.Application.Interface;
using NX_lims_Softlines_Command_System.src.Domain.Share.DependencyInject;
using Template = NX_lims_Softlines_Command_System.src.Domain.Aggregeates.TemplateContext.Template;

namespace NX_lims_Softlines_Command_System.src.Application.Service.DataSheetContext.Calculations
{
    /// <summary>
    /// 计算方案解析器：收集所有已注册的 <see cref="IDataSheetCalculationStrategy"/>，
    /// 按 Priority 从高到低选取唯一命中者。
    /// </summary>
    public class DataSheetCalculationStrategyResolver : IDataSheetCalculationStrategyResolver, IScopedDependency
    {
        private readonly IReadOnlyList<IDataSheetCalculationStrategy> _strategies;

        public DataSheetCalculationStrategyResolver(IEnumerable<IDataSheetCalculationStrategy> strategies)
        {
            _strategies = strategies?.ToList() ?? new List<IDataSheetCalculationStrategy>();
        }

        public IDataSheetCalculationStrategy Resolve(DataSheetCalculationContext context, Template? template)
        {
            if (context == null) throw new ArgumentNullException(nameof(context));

            var candidates = _strategies
                .Where(s => s.CanHandle(context, template))
                .ToList();

            if (candidates.Count == 0)
            {
                throw new InvalidOperationException(
                    $"未找到匹配的数据单计算方案: TestItemId={context.TestItemId}, TemplateUrl={context.TemplateUrl}");
            }

            var maxPriority = candidates.Max(s => s.Priority);
            var top = candidates.Where(s => s.Priority == maxPriority).ToList();

            if (top.Count > 1)
            {
                var modes = string.Join(", ", top.Select(s => s.Mode));
                throw new InvalidOperationException(
                    $"数据单存在多个同级计算方案: {modes}（TestItemId={context.TestItemId}, TemplateUrl={context.TemplateUrl}）");
            }

            return top[0];
        }
    }
}
