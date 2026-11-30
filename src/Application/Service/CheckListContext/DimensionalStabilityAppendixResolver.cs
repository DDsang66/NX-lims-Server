using Microsoft.Extensions.Logging;
using NX_lims_Softlines_Command_System.src.Domain.Aggregeates.CheckListContext;
using NX_lims_Softlines_Command_System.src.Domain.Aggregeates.ParamEngineContext.ConditionPoolContext;
using NX_lims_Softlines_Command_System.src.Domain.Contract.Service.DataSheetContext;
using NX_lims_Softlines_Command_System.src.Domain.Contract.Util;
using NX_lims_Softlines_Command_System.src.Domain.Share.DependencyInject;

namespace NX_lims_Softlines_Command_System.src.Application.Service.CheckListContext
{
    /// <summary>
    /// 洗后尺寸附表（DIM_001）解析器。
    ///
    /// 判定链：检测项是否为 DIM_001 → 条件池 State 是 Fabric 还是 Garment
    /// → 合并全部分包的测点 → 按洗涤次数展开 → 拼书签字典 → 容量校验。
    /// 具体的删表与写入由 <c>CheckListAdapter</c> 执行，本类不接触 Word 对象。
    /// </summary>
    public sealed class DimensionalStabilityAppendixResolver : IDimensionalStabilityAppendixResolver, IScopedDependency
    {
        /// <summary>条件池中决定织物 / 服装的关键字。</summary>
        private const string StateKey = "State";

        /// <summary>织物表的识别标记（表格第 3 行标题）。</summary>
        private const string FabricMarker = "Washing-Fabric";

        /// <summary>服装表的识别标记（表格第 3 行标题）。</summary>
        private const string GarmentMarker = "Washing-Garment";

        /// <summary>织物表预留的书签格数。</summary>
        private const int FabricCapacity = 6;

        /// <summary>服装表预留的书签格数。</summary>
        private const int GarmentCapacity = 2;

        /// <summary>datasheet 侧的纯计算领域服务（分包 / 展开）。</summary>
        private readonly IDataSheetModelDomainService _domainService;

        /// <summary>日志。</summary>
        private readonly ILogger<DimensionalStabilityAppendixResolver> _logger;

        /// <summary>
        /// 构造解析器。
        /// </summary>
        /// <param name="domainService">datasheet 领域规则服务。</param>
        /// <param name="logger">日志。</param>
        /// <exception cref="ArgumentNullException">任一依赖为 null 时抛出。</exception>
        public DimensionalStabilityAppendixResolver(
            IDataSheetModelDomainService domainService,
            ILogger<DimensionalStabilityAppendixResolver> logger)
        {
            _domainService = domainService ?? throw new ArgumentNullException(nameof(domainService));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        /// <inheritdoc />
        public AppendixBookmarkResult? Resolve(CheckListItem item, ConditionPool pool)
        {
            if (item == null) throw new ArgumentNullException(nameof(item));
            if (pool == null) throw new ArgumentNullException(nameof(pool));

            // 非目标项直接返回，零额外开销（不触发分包与展开）
            // 接口 const 不是通过实现继承的成员，必须带接口名限定
            if (!string.Equals(item.TestItemId?.Value, IDimensionalStabilityAppendixResolver.TargetTestItemId,
                    StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            // State 缺失属数据不完整，必须阻断而非静默选一张表
            if (!pool.Conditions.TryGetValue(StateKey, out var rawState))
            {
                throw new InvalidOperationException(
                    $"DIM_001 缺少条件池条件 '{StateKey}'，无法选择洗后尺寸附表" +
                    $"（CheckListId={pool.CheckListId.Value}）");
            }

            var state = rawState?.ToString() ?? string.Empty;

            // 用户确认：条件池里的 State 是干净的键值对，直接精确比较，不做包含匹配
            var isFabric = string.Equals(state, "Fabric", StringComparison.OrdinalIgnoreCase);
            var isGarment = string.Equals(state, "Garment", StringComparison.OrdinalIgnoreCase);

            if (!isFabric && !isGarment)
            {
                throw new InvalidOperationException(
                    $"DIM_001 的条件池 State 取值 '{state}' 无法识别，只支持 Fabric / Garment" +
                    $"（CheckListId={pool.CheckListId.Value}）");
            }

            // 附表不区分分包：把全部分包的测点合并成一个全集，再统一按洗涤次数展开。
            // 若按分包各展开一份，同名字书签会在同一张表里互相覆盖。
            var allTestPointIds = _domainService.PackByParamSet(item)
                .SelectMany(p => p.TestPointIds)
                .Distinct(StringComparer.Ordinal)
                .ToList();

            // ExpandByWashCycle 只读 package.TestPointIds，不读 ParamSet，故第二参数传 null
            var unified = new TestPointPackage(allTestPointIds, null);

            var sample = _domainService.ExpandByWashCycle(item, unified, WashDataKind.Sample);
            var afterWash = _domainService.ExpandByWashCycle(item, unified, WashDataKind.AfterWash);

            // sample 与 afterWash 长度恒等（见 DataSheetModelDomainService 的注释），用一个判容量即可
            var capacity = isFabric ? FabricCapacity : GarmentCapacity;

            if (sample.Length > capacity)
            {
                // 截断会让实验室拿到的 checklist 缺测点，属信息缺失，故阻断而非降级
                throw new InvalidOperationException(
                    $"DIM_001 附表容量不足：{(isFabric ? "Fabric" : "Garment")} 表仅 {capacity} 格，" +
                    $"实际需 {sample.Length} 格（测点 {allTestPointIds.Count} 个）" +
                    $"（CheckListId={pool.CheckListId.Value}）。请调整模板或测点配置。");
            }

            // 书签前缀按区块区分：checklist 模板中 Fabric 与 Garment 两个区块并存，
            // 若共用 Sample_data_n / After_wash_data_n，BookmarkReplacer 会把两处同名书签填成同一份值。
            // 注意：此处与 datasheet 侧（BuildBookmarkMap）**刻意不同**——那边一份模板只有一套数据区，仍用无前缀命名。
            var samplePrefix = isFabric ? "Sample_data_fabric_" : "Sample_data_garment_";
            var afterWashPrefix = isFabric ? "After_wash_data_fabric_" : "After_wash_data_garment_";

            var values = new Dictionary<string, string>(sample.Length * 2, StringComparer.OrdinalIgnoreCase);

            for (var i = 0; i < sample.Length; i++)
            {
                values[$"{samplePrefix}{i + 1}"] = sample[i];
            }

            for (var i = 0; i < afterWash.Length; i++)
            {
                values[$"{afterWashPrefix}{i + 1}"] = afterWash[i];
            }

            _logger.LogDebug(
                "DIM_001 附表：State={State}，保留 {Retain}，测点 {TestPoints} 个，展开 {Count} 格（容量 {Capacity}），书签前缀 {SamplePrefix} / {AfterWashPrefix}",
                state,
                isFabric ? "Fabric" : "Garment",
                allTestPointIds.Count,
                sample.Length,
                capacity,
                samplePrefix,
                afterWashPrefix);

            return new AppendixBookmarkResult(
                RetainMarker: isFabric ? AppendixBookmarkResult.FabricMarker : AppendixBookmarkResult.GarmentMarker,
                RemoveMarker: isFabric ? AppendixBookmarkResult.GarmentMarker : AppendixBookmarkResult.FabricMarker,
                Values: values);
        }
    }
}
