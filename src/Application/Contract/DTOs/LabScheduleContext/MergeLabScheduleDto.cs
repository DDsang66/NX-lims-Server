namespace NX_lims_Softlines_Command_System.src.Application.Contract.DTOs.LabScheduleContext
{
    public record MergeLabScheduleDto
    {
        /// <summary>
        /// 测试清单ID
        /// </summary>
        public Guid ChecklistId { get; set; }

        /// <summary>
        /// 测试单号
        /// </summary>
        public string ReportNumber { get; set; } = string.Empty;

        /// <summary>
        /// 测试组
        /// </summary>
        public string TestGroup { get; set; } = string.Empty;

        /// <summary>
        /// 选中的 DataSheet 文档（每项可单独指定是否复制页眉页脚）。
        /// </summary>
        public MergeDataSheetItemDto[] SelectedDataSheets { get; set; } = Array.Empty<MergeDataSheetItemDto>();
    }
}
