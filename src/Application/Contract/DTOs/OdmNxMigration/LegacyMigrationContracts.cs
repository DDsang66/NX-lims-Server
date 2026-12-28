namespace NX_lims_Softlines_Command_System.src.Application.Contract.DTOs.OdmNxMigration
{
    /// <summary>旧库 → ODM-NX Host 配置导入结果（旧 Web Shell 对外 DTO）。</summary>
    public sealed record LegacyMigrationReport(
        bool Success,
        bool DryRun,
        bool CanApply,
        int PlannedCount,
        int AppliedCount,
        int SkippedCount,
        int WarningCount,
        int ErrorCount,
        IReadOnlyList<LegacyMigrationItem> Items,
        IReadOnlyList<LegacyMigrationIssue> Issues);

    /// <summary>单条旧配置映射/导入结果。</summary>
    public sealed record LegacyMigrationItem(
        string EntityType,
        string Key,
        string Status,
        string? Message = null);

    /// <summary>映射告警/冲突/错误。</summary>
    public sealed record LegacyMigrationIssue(
        string Code,
        string Message,
        string? Target = null);
}
