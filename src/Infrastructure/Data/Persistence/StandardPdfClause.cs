namespace NX_lims_Softlines_Command_System.src.Infrastructure.Data.Persistence;

/// <summary>标准 PDF 版本识别出的条款号。</summary>
public partial class StandardPdfClause
{
    public Guid Id { get; set; }
    public Guid VersionId { get; set; }
    public string ClauseNo { get; set; } = null!;
    public string? Title { get; set; }
    public int PageNo { get; set; }
    public int Level { get; set; }
    public int SortOrder { get; set; }
    public DateTime CreatedAt { get; set; }
}
