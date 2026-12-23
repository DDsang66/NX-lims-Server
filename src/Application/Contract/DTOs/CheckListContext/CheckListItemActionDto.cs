namespace NX_lims_Softlines_Command_System.src.Application.Contract.DTOs.CheckListContext
{
    /// <summary>
    /// LabSchedule 中针对 ChecklistItem 的 Approve / Release / Reject 操作入参。
    /// </summary>
    public record CheckListItemActionDto
    {
        public Guid ChecklistId { get; set; }

        public Guid CheckListItemId { get; set; }

        /// <summary>前端当前行携带的 DataSheetId（可选，实际操作覆盖该 item 下全部 DataSheet）。</summary>
        public Guid? DatasheetId { get; set; }

        /// <summary>Reject 时必填。</summary>
        public string? Reason { get; set; }
    }
}
