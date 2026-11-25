using Mapster;
using NX_lims_Softlines_Command_System.src.Domain.Aggregeates.MmtContext;

namespace NX_lims_Softlines_Command_System.src.Application.Mappings
{
    /// <summary>
    /// MMT 领域 → 持久化实体（写入方向）。
    /// 读库方向不走 Mapster: 各仓储用私有 Map(Reconstitute) 以免 Create 重置 CreatedAt。
    /// 曲线点不在这里 —— 由 IMmtCurveBulkWriter 直接写 DataTable。
    /// </summary>
    public class MmtMappingConfig : IRegister
    {
        public void Register(TypeAdapterConfig config)
        {
            // ── 记录头 ──
            config.NewConfig<Domain.Aggregeates.MmtContext.MmtTest,
                              src.Infrastructure.Data.Persistence.MmtTest>()
                .Map(dest => dest.Id, src => src.Id.Value);

            // ── 试样：10 项指标藏在 Metrics 值对象里，逐个摊平 ──
            config.NewConfig<Domain.Aggregeates.MmtContext.MmtSpecimen,
                              src.Infrastructure.Data.Persistence.MmtSpecimen>()
                .Map(dest => dest.Id, src => src.Id)
                .Map(dest => dest.WtTop, src => src.Metrics.WtTop)
                .Map(dest => dest.WtBottom, src => src.Metrics.WtBottom)
                .Map(dest => dest.ArTop, src => src.Metrics.ArTop)
                .Map(dest => dest.ArBottom, src => src.Metrics.ArBottom)
                .Map(dest => dest.MwrTop, src => src.Metrics.MwrTop)
                .Map(dest => dest.MwrBottom, src => src.Metrics.MwrBottom)
                .Map(dest => dest.SsTop, src => src.Metrics.SsTop)
                .Map(dest => dest.SsBottom, src => src.Metrics.SsBottom)
                .Map(dest => dest.Aopi, src => src.Metrics.Aopi)
                .Map(dest => dest.Ommc, src => src.Metrics.Ommc);
            // test_id 由仓储按父聚合补（Mapster 映射单条时看不到父节点）

            // ── 修正系数 ──
            config.NewConfig<Domain.Aggregeates.MmtContext.MmtCalibrationConfig,
                              src.Infrastructure.Data.Persistence.MmtCalibrationConfig>()
                .Map(dest => dest.Id, src => src.Id.Value);
        }
    }
}
