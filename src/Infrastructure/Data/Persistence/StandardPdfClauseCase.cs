namespace NX_lims_Softlines_Command_System.src.Infrastructure.Data.Persistence;

/// <summary>条款关联的实际案例（目前为后续整合预留）。</summary>
public partial class StandardPdfClauseCase
{
    public Guid Id { get; set; }
    public Guid ClauseId { get; set; }
    public string? CaseTitle { get; set; }
    public string? CaseReference { get; set; }
    public string? CaseUrl { get; set; }
    public string? Summary { get; set; }
    public int SortOrder { get; set; }
    public DateTime CreatedAt { get; set; }
}
