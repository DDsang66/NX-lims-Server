using NX_lims_Softlines_Command_System.src.Application.Contract.DTOs.StandardPdfContext;
using NX_lims_Softlines_Command_System.src.Domain.Share;
using NX_lims_Softlines_Command_System.src.Domain.Share.DependencyInject;

namespace NX_lims_Softlines_Command_System.src.Application.Interface.StandardPdfContext;

public interface IStandardPdfService : IScopedDependency
{
    /// <summary>标准列表：一行一个标准，带所有 PDF 版本。</summary>
    Task<Result<List<StandardPdfStandardDto>>> GetListAsync(string? keyword, CancellationToken ct);

    /// <summary>上传某个标准的新版本 PDF。</summary>
    Task<Result<StandardPdfVersionDto>> UploadAsync(UploadStandardPdfDto dto, string actor, CancellationToken ct);

    /// <summary>编辑版本信息或替换 PDF。</summary>
    Task<Result<StandardPdfVersionDto>> UpdateAsync(Guid id, UpdateStandardPdfDto dto, string actor, CancellationToken ct);

    /// <summary>定位版本对应的物理文件（用于浏览/下载）。</summary>
    Task<Result<StandardPdfFileDto>> GetFileAsync(Guid id, CancellationToken ct);

    /// <summary>删除单个 PDF 版本及其文件。</summary>
    Task<Result> DeleteAsync(Guid id, CancellationToken ct);

    /// <summary>删除某个标准下的全部 PDF 版本及文件。</summary>
    Task<Result> DeleteStandardAsync(string standardCode, CancellationToken ct);

    /// <summary>获取某个版本识别出的条款号。</summary>
    Task<Result<List<StandardPdfClauseDto>>> GetClausesAsync(Guid versionId, CancellationToken ct);

    /// <summary>获取某个条款关联的实际案例（未整合时为空列表）。</summary>
    Task<Result<StandardPdfClauseCasesDto>> GetClauseCasesAsync(Guid clauseId, CancellationToken ct);

    /// <summary>重新自动识别某个版本的条款号并保存。</summary>
    Task<Result<List<StandardPdfClauseDto>>> RecognizeClausesAsync(Guid versionId, CancellationToken ct);
}
