namespace NX_lims_Softlines_Command_System.src.Application.Contract.DTOs.DataSheetConetxt
{
    /// <summary>
    /// DataEditor Calculate 请求体。
    /// </summary>
    public record CalculateDataSheetDto
    {
        /// <summary>
        /// 数据单 ID（GUID 字符串）。
        /// </summary>
        public string? DatasheetId { get; set; }
    }
}
