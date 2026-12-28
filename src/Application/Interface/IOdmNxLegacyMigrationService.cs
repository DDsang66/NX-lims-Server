using NX_lims_Softlines_Command_System.src.Application.Contract.DTOs.OdmNxMigration;

namespace NX_lims_Softlines_Command_System.src.Application.Interface
{
    /// <summary>
    /// 旧库 → ODM-NX Host 新库配置迁移端口：
    /// 旧 Web Shell 负责读取旧库并转换为 Host 中性配置，调用 Host 导入服务并返回报告。
    /// </summary>
    public interface IOdmNxLegacyMigrationService
    {
        /// <summary>dry-run 预演：只校验与生成报告，不写 Host 新库。</summary>
        Task<LegacyMigrationReport> DryRunAsync(CancellationToken cancellationToken = default);

        /// <summary>执行导入：校验通过后写入 Host 新库；存在错误时不写入任何数据。</summary>
        Task<LegacyMigrationReport> ApplyAsync(CancellationToken cancellationToken = default);
    }
}
