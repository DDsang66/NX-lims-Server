using NX_lims_Softlines_Command_System.src.Application.Contract.DTOs.OdmNxMigration;
using NX_lims_Softlines_Command_System.src.Application.Interface;
using OdmNx.Host.Application.Contracts;
using OdmNx.Host.Application.Interfaces;

namespace NX_lims_Softlines_Command_System.src.Application.Service.OdmNxShell.Migration
{
    /// <summary>
    /// 旧 Web Shell 的配置迁移服务：组合旧库映射器与 Host 中性配置导入服务。
    /// Host 只接收中性配置；旧库连接与旧模型转换均留在旧 Web 宿主侧。
    /// </summary>
    internal sealed class OdmNxLegacyMigrationService : IOdmNxLegacyMigrationService
    {
        private readonly LegacyToHostConfigurationMapper _mapper;
        private readonly IConfigurationImportService _importService;

        public OdmNxLegacyMigrationService(
            LegacyToHostConfigurationMapper mapper,
            IConfigurationImportService importService)
        {
            _mapper = mapper ?? throw new ArgumentNullException(nameof(mapper));
            _importService = importService ?? throw new ArgumentNullException(nameof(importService));
        }

        /// <inheritdoc />
        public async Task<LegacyMigrationReport> DryRunAsync(CancellationToken cancellationToken = default)
        {
            var mapping = await _mapper.BuildAsync(cancellationToken);
            var result = await _importService.DryRunAsync(mapping.Request, cancellationToken);
            return ToReport(mapping, result, dryRun: true);
        }

        /// <inheritdoc />
        public async Task<LegacyMigrationReport> ApplyAsync(CancellationToken cancellationToken = default)
        {
            var mapping = await _mapper.BuildAsync(cancellationToken);
            var result = await _importService.ApplyAsync(mapping.Request, cancellationToken);
            return ToReport(mapping, result, dryRun: false);
        }

        private static LegacyMigrationReport ToReport(
            LegacyToHostConfigurationMapper.LegacyMappingResult mapping,
            Result<ConfigurationImportReport> hostResult,
            bool dryRun)
        {
            var issues = new List<LegacyMigrationIssue>(mapping.Issues);
            if (hostResult.IsFailure)
            {
                var error = hostResult.Error!;
                issues.Add(new LegacyMigrationIssue(error.Code, error.Message, null));
                return new LegacyMigrationReport(
                    Success: false,
                    DryRun: dryRun,
                    CanApply: false,
                    PlannedCount: 0,
                    AppliedCount: 0,
                    SkippedCount: 0,
                    WarningCount: mapping.Issues.Count,
                    ErrorCount: 1,
                    Items: Array.Empty<LegacyMigrationItem>(),
                    Issues: issues);
            }

            var report = hostResult.Value!;
            foreach (var issue in report.Issues)
            {
                issues.Add(new LegacyMigrationIssue(
                    issue.Code,
                    $"Host: {issue.Message}",
                    issue.Target));
            }

            return new LegacyMigrationReport(
                Success: true,
                DryRun: dryRun,
                CanApply: report.CanApply,
                PlannedCount: report.PlannedCount,
                AppliedCount: report.AppliedCount,
                SkippedCount: report.SkippedCount,
                WarningCount: report.WarningCount + mapping.Issues.Count,
                ErrorCount: report.ErrorCount,
                Items: report.Items.Select(item => new LegacyMigrationItem(
                    item.EntityType,
                    item.Key,
                    item.Status.ToString(),
                    item.Message)).ToArray(),
                Issues: issues);
        }
    }
}
