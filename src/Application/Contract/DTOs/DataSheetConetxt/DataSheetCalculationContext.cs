namespace NX_lims_Softlines_Command_System.src.Application.Contract.DTOs.DataSheetConetxt
{
    /// <summary>
    /// 数据单自动计算的上下文信息。
    /// 计算器可据此按检测项选择对应的计算规则。
    /// </summary>
    /// <param name="DataSheetId">数据单 ID。</param>
    /// <param name="ReportNumber">报告编号。</param>
    /// <param name="TestItemId">测试项目 ID（如 DIM_001）。</param>
    /// <param name="ModelKey">模型业务唯一键，可为空。</param>
    /// <param name="TemplateUrl">该数据单实际使用的模板相对 URL，可为空。</param>
    public sealed record DataSheetCalculationContext(
        Guid DataSheetId,
        string ReportNumber,
        string TestItemId,
        string? ModelKey = null,
        string? TemplateUrl = null);
}
