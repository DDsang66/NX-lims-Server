namespace NX_lims_Softlines_Command_System.src.Infrastructure.Data.Persistence;

/// <summary>
/// 标准 PDF 文件版本（一个标准可上传多个版本）。
/// 对应表 standard_pdf_version，见 Scripts/CreateStandardPdf.sql。
/// </summary>
public partial class StandardPdfVersion
{
    public Guid Id { get; set; }

    public string StandardCode { get; set; } = null!;

    public string? Remark { get; set; }

    public string VersionNo { get; set; } = null!;

    /// <summary>上传时的原始文件名。</summary>
    public string FileName { get; set; } = null!;

    /// <summary>相对 wwwroot 的存储路径（正斜杠）。</summary>
    public string StoragePath { get; set; } = null!;

    public long FileSize { get; set; }

    /// <summary>条款号，逗号分隔（如 3.1,5.2,6.1）。</summary>
    public string? ClauseNumbers { get; set; }

    public string? UploadedBy { get; set; }

    public DateTime UploadedAt { get; set; }

    public string? EditedBy { get; set; }

    public DateTime? EditedAt { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime? UpdatedAt { get; set; }
}
