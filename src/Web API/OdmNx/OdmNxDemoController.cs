using Microsoft.AspNetCore.Mvc;
using NX_lims_Softlines_Command_System.src.Application.Contract.DTOs.OdmNxConfiguration;
using NX_lims_Softlines_Command_System.src.Application.Interface;
using NX_lims_Softlines_Command_System.src.Domain.Share;

namespace NX_lims_Softlines_Command_System.src.Web_API.OdmNx
{
    /// <summary>Cycle 0 演示环境 Seed API（可重复执行，创建 Pilling 示例主数据与规则）。</summary>
    [ApiController]
    [Route("api/odm-nx/demo")]
    public sealed class OdmNxDemoController : ControllerBase
    {
        private readonly IOdmNxDemoSeedService _seed;

        public OdmNxDemoController(IOdmNxDemoSeedService seed)
        {
            _seed = seed ?? throw new ArgumentNullException(nameof(seed));
        }

        /// <summary>创建或补齐 Pilling（PFO_008）演示配置：参数、测试项目、标准、买家套餐、DSL 规则草稿→发布→激活。</summary>
        [HttpPost("seed")]
        public Task<Result<OdmNxDemoSeedReport>> SeedPillingDemoAsync(CancellationToken ct)
            => _seed.SeedPillingDemoAsync(ct);
    }
}
