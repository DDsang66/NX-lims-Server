using Microsoft.AspNetCore.Http;

namespace NX_lims_Softlines_Command_System.src.Application.Contract.DTOs.StandardPdfContext;

/// <summary>单个标准 PDF 版本。</summary>
public record StandardPdfVersionDto
{
    public Guid Id { get; set; }
    public string StandardCode { get; set; } = string.Empty;
    public string? Remark { get; set; }
    public string VersionNo { get; set; } = string.Empty;
    public string FileName { get; set; } = string.Empty;
    public long FileSize { get; set; }
    public List<string> Clauses { get; set; } = new();
    public string? UploadedBy { get; set; }
    public DateTime UploadedAt { get; set; }
    public string? EditedBy { get; set; }
    public DateTime? EditedAt { get; set; }
}

/// <summary>按标准聚合的列表行（一行一个标准，展开看版本）。</summary>
public record StandardPdfStandardDto
{
    public string StandardCode { get; set; } = string.Empty;
    public string? Remark { get; set; }
    public StandardPdfVersionDto? LatestVersion { get; set; }
    public List<StandardPdfVersionDto> Versions { get; set; } = new();
}

/// <summary>上传新版本（multipart/form-data）。</summary>
public class UploadStandardPdfDto
{
    public string StandardCode { get; set; } = string.Empty;
    public string? Remark { get; set; }
    public string VersionNo { get; set; } = string.Empty;
    public string? ClauseNumbers { get; set; }
    public IFormFile? File { get; set; }
}

/// <summary>编辑版本信息/替换 PDF（multipart/form-data）。</summary>
public class UpdateStandardPdfDto
{
    public string StandardCode { get; set; } = string.Empty;
    public string? Remark { get; set; }
    public string VersionNo { get; set; } = string.Empty;
    public string? ClauseNumbers { get; set; }
    public IFormFile? File { get; set; }
}

/// <summary>服务层解析出的物理文件信息。</summary>
public record StandardPdfFileDto
{
    public string PhysicalPath { get; set; } = string.Empty;
    public string FileName { get; set; } = string.Empty;
    public string ContentType { get; set; } = "application/pdf";
}

/// <summary>PDF 条款号。</summary>
public record StandardPdfClauseDto
{
    public Guid Id { get; set; }
    public Guid VersionId { get; set; }
    public string ClauseNo { get; set; } = string.Empty;
    public string? Title { get; set; }
    public int PageNo { get; set; }
    public int Level { get; set; }
    public int SortOrder { get; set; }
}

/// <summary>条款关联的实际案例。</summary>
public record StandardPdfClauseCaseDto
{
    public Guid Id { get; set; }
    public Guid ClauseId { get; set; }
    public string? CaseTitle { get; set; }
    public string? CaseReference { get; set; }
    public string? CaseUrl { get; set; }
    public string? Summary { get; set; }
    public int SortOrder { get; set; }
}

/// <summary>某个条款的实际案例返回。</summary>
public record StandardPdfClauseCasesDto
{
    public Guid ClauseId { get; set; }
    public string ClauseNo { get; set; } = string.Empty;
    public string? Title { get; set; }
    public int PageNo { get; set; }
    public List<StandardPdfClauseCaseDto> Cases { get; set; } = new();
}
