namespace NX_lims_Softlines_Command_System.src.Application.Contract.DTOs.PhysicalWeightContext;

/// <summary>克重页「系统单」下拉项 — 来自新审单链路（check_list）</summary>
public class PhysicalWeightSystemOrderDto
{
    /// <summary>报告号（check_list.order_id）</summary>
    public string ReportNumber { get; set; } = string.Empty;

    /// <summary>对应的审单清单 ID（追溯用）</summary>
    public Guid CheckListId { get; set; }

    /// <summary>清单创建时间</summary>
    public DateTime CreatedTime { get; set; }
}
