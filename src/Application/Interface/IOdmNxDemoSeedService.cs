using NX_lims_Softlines_Command_System.src.Application.Contract.DTOs.OdmNxConfiguration;
using NX_lims_Softlines_Command_System.src.Domain.Share;

namespace NX_lims_Softlines_Command_System.src.Application.Interface
{
    /// <summary>Cycle 0 演示环境 Seed 服务：通过 Host 原生配置链路创建可重复的 Pilling 演示数据。</summary>
    public interface IOdmNxDemoSeedService
    {
        Task<Result<OdmNxDemoSeedReport>> SeedPillingDemoAsync(CancellationToken ct = default);
    }
}
