using Microsoft.AspNetCore.Mvc;
using NX_lims_Softlines_Command_System.src.Application.Contract.DTOs.OdmNxMigration;
using NX_lims_Softlines_Command_System.src.Application.Interface;

namespace NX_lims_Softlines_Command_System.src.Web_API.OdmNx
{
    /// <summary>
    /// 旧库 → ODM-NX Host 新库配置迁移入口（旧 Web 外层 Shell）。
    /// dry-run 只校验不写库；apply 在无错误时写入 Host 新库。
    /// </summary>
    [ApiController]
    [Route("api/odm-nx/migration")]
    public sealed class OdmNxMigrationController : ControllerBase
    {
        private readonly IOdmNxLegacyMigrationService _migrationService;

        public OdmNxMigrationController(IOdmNxLegacyMigrationService migrationService)
        {
            _migrationService = migrationService ?? throw new ArgumentNullException(nameof(migrationService));
        }

        /// <summary>预演旧配置到 Host 新库的映射与导入校验。</summary>
        [HttpPost("dry-run")]
        public Task<LegacyMigrationReport> DryRunAsync(CancellationToken ct)
            => _migrationService.DryRunAsync(ct);

        /// <summary>执行旧配置到 Host 新库的导入。</summary>
        [HttpPost("apply")]
        public Task<LegacyMigrationReport> ApplyAsync(CancellationToken ct)
            => _migrationService.ApplyAsync(ct);
    }
}
