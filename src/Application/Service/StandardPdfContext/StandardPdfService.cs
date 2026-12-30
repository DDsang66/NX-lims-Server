using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using NX_lims_Softlines_Command_System.src.Application.Contract.DTOs.StandardPdfContext;
using NX_lims_Softlines_Command_System.src.Application.Interface.StandardPdfContext;
using NX_lims_Softlines_Command_System.src.Domain.Share;
using NX_lims_Softlines_Command_System.src.Domain.Share.DependencyInject;
using NX_lims_Softlines_Command_System.src.Infrastructure.Data.Persistence;

namespace NX_lims_Softlines_Command_System.src.Application.Service.StandardPdfContext;

/// <summary>
/// Standard PDF 服务：按标准分组返回版本、保存/替换 PDF 文件。
/// 文件落在 wwwroot/StandardPdf/&lt;标准号&gt;/ 下，数据库只存相对路径。
/// </summary>
public class StandardPdfService : IStandardPdfService, IScopedDependency
{
    private const long MaxFileSizeBytes = 200L * 1024 * 1024;
    private static readonly char[] ClauseSeparators = { ',', '，', ';', '；', '\n', '\r' };

    private readonly dbContext _db;
    private readonly IWebHostEnvironment _env;
    private readonly IPdfClauseExtractor _clauseExtractor;

    public StandardPdfService(dbContext db, IWebHostEnvironment env, IPdfClauseExtractor clauseExtractor)
    {
        _db = db;
        _env = env;
        _clauseExtractor = clauseExtractor;
    }

    public async Task<Result<List<StandardPdfStandardDto>>> GetListAsync(string? keyword, CancellationToken ct)
    {
        var versions = await _db.StandardPdfVersions
            .AsNoTracking()
            .OrderByDescending(v => v.UploadedAt)
            .ToListAsync(ct);

        var versionGroups = versions
            .GroupBy(v => (v.StandardCode ?? string.Empty).Trim(), StringComparer.OrdinalIgnoreCase)
            .Where(g => !string.IsNullOrEmpty(g.Key))
            .ToDictionary(
                g => g.Key,
                g => g.OrderByDescending(v => v.UploadedAt).Select(ToDto).ToList(),
                StringComparer.OrdinalIgnoreCase);

        // 列表完全来自 standard_pdf_version，只展示已上传过 PDF 的标准
        var groups = new Dictionary<string, StandardPdfStandardDto>(StringComparer.OrdinalIgnoreCase);
        foreach (var (code, standardVersions) in versionGroups)
        {
            groups[code] = new StandardPdfStandardDto
            {
                StandardCode = code,
                Remark = standardVersions.FirstOrDefault()?.Remark,
                LatestVersion = standardVersions.FirstOrDefault(),
                Versions = standardVersions
            };
        }

        IEnumerable<StandardPdfStandardDto> query = groups.Values;

        if (!string.IsNullOrWhiteSpace(keyword))
        {
            var k = keyword.Trim();
            query = query.Where(g =>
                g.StandardCode.Contains(k, StringComparison.OrdinalIgnoreCase)
                || (g.Remark ?? string.Empty).Contains(k, StringComparison.OrdinalIgnoreCase)
                || g.Versions.Any(v => v.VersionNo.Contains(k, StringComparison.OrdinalIgnoreCase)));
        }

        var result = query
            .OrderBy(g => g.StandardCode, StringComparer.OrdinalIgnoreCase)
            .ToList();

        return Result<List<StandardPdfStandardDto>>.Ok(result);
    }

    public async Task<Result<StandardPdfVersionDto>> UploadAsync(UploadStandardPdfDto dto, string actor, CancellationToken ct)
    {
        var standardCode = (dto.StandardCode ?? string.Empty).Trim();
        var versionNo = (dto.VersionNo ?? string.Empty).Trim();

        if (string.IsNullOrWhiteSpace(standardCode))
            return Result<StandardPdfVersionDto>.Fail("标准号不能为空");
        if (string.IsNullOrWhiteSpace(versionNo))
            return Result<StandardPdfVersionDto>.Fail("版本号不能为空");

        var pdfError = await ValidatePdfAsync(dto.File, ct);
        if (pdfError != null)
            return Result<StandardPdfVersionDto>.Fail(pdfError);

        var exists = await _db.StandardPdfVersions.AnyAsync(
            v => v.StandardCode == standardCode && v.VersionNo == versionNo, ct);
        if (exists)
            return Result<StandardPdfVersionDto>.Fail($"标准 {standardCode} 的版本 {versionNo} 已存在");

        var remark = (dto.Remark ?? string.Empty).Trim();

        var now = DateTime.Now;
        var storagePath = await SavePdfAsync(standardCode, dto.File!, ct);

        var entity = new StandardPdfVersion
        {
            Id = Guid.NewGuid(),
            StandardCode = standardCode,
            Remark = string.IsNullOrWhiteSpace(remark) ? null : remark,
            VersionNo = versionNo,
            FileName = NormalizeFileName(dto.File!.FileName),
            StoragePath = storagePath,
            FileSize = dto.File.Length,
            ClauseNumbers = NormalizeClauses(dto.ClauseNumbers),
            UploadedBy = actor,
            UploadedAt = now,
            CreatedAt = now
        };

        try
        {
            await _db.StandardPdfVersions.AddAsync(entity, ct);
            await _db.SaveChangesAsync(ct);
        }
        catch
        {
            DeleteStoredFile(entity.StoragePath);
            throw;
        }

        try
        {
            await ReplaceClausesAsync(entity.Id, entity.StoragePath, ct);
        }
        catch
        {
            // 条款识别失败不影响 PDF 上传成功
        }

        return Result<StandardPdfVersionDto>.Ok(ToDto(entity));
    }

    public async Task<Result<StandardPdfVersionDto>> UpdateAsync(Guid id, UpdateStandardPdfDto dto, string actor, CancellationToken ct)
    {
        var entity = await _db.StandardPdfVersions.FirstOrDefaultAsync(v => v.Id == id, ct);
        if (entity == null)
            return Result<StandardPdfVersionDto>.Fail("标准 PDF 版本不存在");

        var standardCode = (dto.StandardCode ?? string.Empty).Trim();
        var versionNo = (dto.VersionNo ?? string.Empty).Trim();

        if (string.IsNullOrWhiteSpace(standardCode))
            return Result<StandardPdfVersionDto>.Fail("标准号不能为空");
        if (string.IsNullOrWhiteSpace(versionNo))
            return Result<StandardPdfVersionDto>.Fail("版本号不能为空");

        var duplicate = await _db.StandardPdfVersions.AnyAsync(
            v => v.Id != id && v.StandardCode == standardCode && v.VersionNo == versionNo, ct);
        if (duplicate)
            return Result<StandardPdfVersionDto>.Fail($"标准 {standardCode} 的版本 {versionNo} 已存在");

        string? newStoragePath = null;
        if (dto.File != null)
        {
            var pdfError = await ValidatePdfAsync(dto.File, ct);
            if (pdfError != null)
                return Result<StandardPdfVersionDto>.Fail(pdfError);

            newStoragePath = await SavePdfAsync(standardCode, dto.File, ct);
        }

        var oldStoragePath = entity.StoragePath;
        var now = DateTime.Now;

        entity.StandardCode = standardCode;
        entity.Remark = string.IsNullOrWhiteSpace(dto.Remark)
            ? null
            : dto.Remark.Trim();
        entity.VersionNo = versionNo;
        entity.ClauseNumbers = NormalizeClauses(dto.ClauseNumbers);
        entity.EditedBy = actor;
        entity.EditedAt = now;
        entity.UpdatedAt = now;

        if (dto.File != null && newStoragePath != null)
        {
            entity.FileName = NormalizeFileName(dto.File.FileName);
            entity.StoragePath = newStoragePath;
            entity.FileSize = dto.File.Length;
        }

        try
        {
            await _db.SaveChangesAsync(ct);
        }
        catch
        {
            if (newStoragePath != null)
                DeleteStoredFile(newStoragePath);
            throw;
        }

        if (dto.File != null && newStoragePath != null && !string.Equals(oldStoragePath, newStoragePath, StringComparison.OrdinalIgnoreCase))
            DeleteStoredFile(oldStoragePath);

        if (dto.File != null && newStoragePath != null)
        {
            try
            {
                await ReplaceClausesAsync(entity.Id, entity.StoragePath, ct);
            }
            catch
            {
                // 条款识别失败不影响文件更新
            }
        }

        return Result<StandardPdfVersionDto>.Ok(ToDto(entity));
    }

    public async Task<Result<StandardPdfFileDto>> GetFileAsync(Guid id, CancellationToken ct)
    {
        var entity = await _db.StandardPdfVersions
            .AsNoTracking()
            .FirstOrDefaultAsync(v => v.Id == id, ct);
        if (entity == null)
            return Result<StandardPdfFileDto>.Fail("标准 PDF 版本不存在");

        var physicalPath = ResolvePhysicalPath(entity.StoragePath);
        if (physicalPath == null || !File.Exists(physicalPath))
            return Result<StandardPdfFileDto>.Fail("PDF 文件不存在");

        return Result<StandardPdfFileDto>.Ok(new StandardPdfFileDto
        {
            PhysicalPath = physicalPath,
            FileName = string.IsNullOrWhiteSpace(entity.FileName)
                ? $"{entity.StandardCode}_{entity.VersionNo}.pdf"
                : entity.FileName,
            ContentType = "application/pdf"
        });
    }

    public async Task<Result> DeleteAsync(Guid id, CancellationToken ct)
    {
        var entity = await _db.StandardPdfVersions.FirstOrDefaultAsync(v => v.Id == id, ct);
        if (entity == null)
            return Result.Fail("标准 PDF 版本不存在");

        var versionIds = new List<Guid> { entity.Id };
        await RemoveClausesForVersionsAsync(versionIds, ct);
        _db.StandardPdfVersions.Remove(entity);
        await _db.SaveChangesAsync(ct);
        DeleteStoredFile(entity.StoragePath);

        return Result.Ok();
    }

    public async Task<Result> DeleteStandardAsync(string standardCode, CancellationToken ct)
    {
        var code = (standardCode ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(code))
            return Result.Fail("标准号不能为空");

        var entities = await _db.StandardPdfVersions
            .Where(v => v.StandardCode == code)
            .ToListAsync(ct);
        if (entities.Count == 0)
            return Result.Fail("该标准下没有可删除的 PDF 版本");

        await RemoveClausesForVersionsAsync(entities.Select(e => e.Id).ToList(), ct);
        _db.StandardPdfVersions.RemoveRange(entities);
        await _db.SaveChangesAsync(ct);

        foreach (var entity in entities)
            DeleteStoredFile(entity.StoragePath);

        return Result.Ok();
    }

    public async Task<Result<List<StandardPdfClauseDto>>> GetClausesAsync(Guid versionId, CancellationToken ct)
    {
        var exists = await _db.StandardPdfVersions.AnyAsync(v => v.Id == versionId, ct);
        if (!exists)
            return Result<List<StandardPdfClauseDto>>.Fail("标准 PDF 版本不存在");

        var clauseEntities = await _db.StandardPdfClauses
            .AsNoTracking()
            .Where(c => c.VersionId == versionId)
            .OrderBy(c => c.SortOrder)
            .ToListAsync(ct);

        return Result<List<StandardPdfClauseDto>>.Ok(clauseEntities.Select(ToClauseDto).ToList());
    }

    public async Task<Result<StandardPdfClauseCasesDto>> GetClauseCasesAsync(Guid clauseId, CancellationToken ct)
    {
        var clause = await _db.StandardPdfClauses
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == clauseId, ct);
        if (clause == null)
            return Result<StandardPdfClauseCasesDto>.Fail("条款不存在");

        var caseEntities = await _db.StandardPdfClauseCases
            .AsNoTracking()
            .Where(c => c.ClauseId == clauseId)
            .OrderBy(c => c.SortOrder)
            .ToListAsync(ct);

        return Result<StandardPdfClauseCasesDto>.Ok(new StandardPdfClauseCasesDto
        {
            ClauseId = clause.Id,
            ClauseNo = clause.ClauseNo,
            Title = clause.Title,
            PageNo = clause.PageNo,
            Cases = caseEntities.Select(ToClauseCaseDto).ToList()
        });
    }

    public async Task<Result<List<StandardPdfClauseDto>>> RecognizeClausesAsync(Guid versionId, CancellationToken ct)
    {
        var entity = await _db.StandardPdfVersions
            .AsNoTracking()
            .FirstOrDefaultAsync(v => v.Id == versionId, ct);
        if (entity == null)
            return Result<List<StandardPdfClauseDto>>.Fail("标准 PDF 版本不存在");

        var physicalPath = ResolvePhysicalPath(entity.StoragePath);
        if (physicalPath == null || !File.Exists(physicalPath))
            return Result<List<StandardPdfClauseDto>>.Fail("PDF 文件不存在");

        try
        {
            await ReplaceClausesAsync(entity.Id, entity.StoragePath, ct);
        }
        catch (Exception ex)
        {
            return Result<List<StandardPdfClauseDto>>.Fail("条款号识别失败：" + ex.Message);
        }

        var clauseEntities = await _db.StandardPdfClauses
            .AsNoTracking()
            .Where(c => c.VersionId == versionId)
            .OrderBy(c => c.SortOrder)
            .ToListAsync(ct);

        return Result<List<StandardPdfClauseDto>>.Ok(clauseEntities.Select(ToClauseDto).ToList());
    }

    private async Task ReplaceClausesAsync(Guid versionId, string storagePath, CancellationToken ct)
    {
        await RemoveClausesForVersionsAsync(new List<Guid> { versionId }, ct);

        var physicalPath = ResolvePhysicalPath(storagePath);
        if (physicalPath == null || !File.Exists(physicalPath))
            return;

        var extracted = _clauseExtractor.Extract(physicalPath);
        if (extracted.Count == 0)
            return;

        var now = DateTime.Now;
        var entities = extracted
            .Select((item, index) => new StandardPdfClause
            {
                Id = Guid.NewGuid(),
                VersionId = versionId,
                ClauseNo = item.ClauseNo,
                Title = item.Title,
                PageNo = item.PageNo,
                Level = item.Level,
                SortOrder = index,
                CreatedAt = now
            })
            .ToList();

        await _db.StandardPdfClauses.AddRangeAsync(entities, ct);
        await _db.SaveChangesAsync(ct);
    }

    private async Task RemoveClausesForVersionsAsync(List<Guid> versionIds, CancellationToken ct)
    {
        if (versionIds.Count == 0)
            return;

        var clauseIds = await _db.StandardPdfClauses
            .Where(c => versionIds.Contains(c.VersionId))
            .Select(c => c.Id)
            .ToListAsync(ct);
        if (clauseIds.Count == 0)
            return;

        var cases = await _db.StandardPdfClauseCases
            .Where(c => clauseIds.Contains(c.ClauseId))
            .ToListAsync(ct);
        if (cases.Count > 0)
            _db.StandardPdfClauseCases.RemoveRange(cases);

        var clauses = await _db.StandardPdfClauses
            .Where(c => clauseIds.Contains(c.Id))
            .ToListAsync(ct);
        _db.StandardPdfClauses.RemoveRange(clauses);
        await _db.SaveChangesAsync(ct);
    }

    private static StandardPdfClauseDto ToClauseDto(StandardPdfClause c) => new()
    {
        Id = c.Id,
        VersionId = c.VersionId,
        ClauseNo = c.ClauseNo,
        Title = c.Title,
        PageNo = c.PageNo,
        Level = c.Level,
        SortOrder = c.SortOrder
    };

    private static StandardPdfClauseCaseDto ToClauseCaseDto(StandardPdfClauseCase c) => new()
    {
        Id = c.Id,
        ClauseId = c.ClauseId,
        CaseTitle = c.CaseTitle,
        CaseReference = c.CaseReference,
        CaseUrl = c.CaseUrl,
        Summary = c.Summary,
        SortOrder = c.SortOrder
    };

    private static StandardPdfVersionDto ToDto(StandardPdfVersion entity) => new()
    {
        Id = entity.Id,
        StandardCode = entity.StandardCode,
        Remark = entity.Remark,
        VersionNo = entity.VersionNo,
        FileName = entity.FileName,
        FileSize = entity.FileSize,
        Clauses = SplitClauses(entity.ClauseNumbers),
        UploadedBy = entity.UploadedBy,
        UploadedAt = entity.UploadedAt,
        EditedBy = entity.EditedBy,
        EditedAt = entity.EditedAt
    };

    private static List<string> SplitClauses(string? clauseNumbers)
    {
        if (string.IsNullOrWhiteSpace(clauseNumbers))
            return new List<string>();

        return clauseNumbers
            .Split(ClauseSeparators, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static string? NormalizeClauses(string? clauseNumbers)
    {
        var clauses = SplitClauses(clauseNumbers);
        return clauses.Count == 0 ? null : string.Join(",", clauses);
    }

    private static async Task<string?> ValidatePdfAsync(IFormFile? file, CancellationToken ct)
    {
        if (file == null || file.Length == 0)
            return "请选择 PDF 文件";

        if (file.Length > MaxFileSizeBytes)
            return "PDF 文件不能超过 200 MB";

        if (!string.Equals(Path.GetExtension(file.FileName), ".pdf", StringComparison.OrdinalIgnoreCase))
            return "只允许上传 PDF 文件";

        await using var stream = file.OpenReadStream();
        var header = new byte[4];
        var read = await stream.ReadAsync(header.AsMemory(0, 4), ct);
        if (read < 4 || header[0] != 0x25 || header[1] != 0x50 || header[2] != 0x44 || header[3] != 0x46)
            return "文件内容不是有效的 PDF";

        return null;
    }

    private static string NormalizeFileName(string? fileName)
    {
        var name = Path.GetFileName(fileName ?? string.Empty).Trim();
        return string.IsNullOrWhiteSpace(name) ? "standard.pdf" : name;
    }

    private static string SanitizeFolderName(string standardCode)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var chars = standardCode
            .Select(ch => invalid.Contains(ch) || ch == '/' || ch == '\\' ? '_' : ch)
            .ToArray();
        var folder = new string(chars).Trim();
        if (string.IsNullOrWhiteSpace(folder) || folder == "." || folder == "..")
            folder = "default";
        return folder.Length > 80 ? folder[..80] : folder;
    }

    private async Task<string> SavePdfAsync(string standardCode, IFormFile file, CancellationToken ct)
    {
        var folderName = SanitizeFolderName(standardCode);
        var folderPath = Path.Combine(GetWebRoot(), "StandardPdf", folderName);
        Directory.CreateDirectory(folderPath);

        var storedFileName = $"{Guid.NewGuid():N}.pdf";
        var fullPath = Path.Combine(folderPath, storedFileName);

        await using (var input = file.OpenReadStream())
        await using (var output = new FileStream(fullPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        {
            await input.CopyToAsync(output, ct);
        }

        return $"StandardPdf/{folderName}/{storedFileName}";
    }

    private string GetWebRoot()
    {
        return string.IsNullOrWhiteSpace(_env.WebRootPath)
            ? Path.Combine(_env.ContentRootPath, "wwwroot")
            : _env.WebRootPath;
    }

    private string? ResolvePhysicalPath(string? storagePath)
    {
        if (string.IsNullOrWhiteSpace(storagePath))
            return null;

        var webRoot = Path.GetFullPath(GetWebRoot());
        var pdfRoot = Path.GetFullPath(Path.Combine(webRoot, "StandardPdf"));
        var relative = storagePath.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar);
        var fullPath = Path.GetFullPath(Path.Combine(webRoot, relative));

        if (!fullPath.StartsWith(pdfRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            return null;

        return fullPath;
    }

    private void DeleteStoredFile(string? storagePath)
    {
        try
        {
            var fullPath = ResolvePhysicalPath(storagePath);
            if (fullPath != null && File.Exists(fullPath))
                File.Delete(fullPath);
        }
        catch
        {
            // 文件清理失败不影响主流程
        }
    }
}
