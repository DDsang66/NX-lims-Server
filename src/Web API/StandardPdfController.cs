using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NX_lims_Softlines_Command_System.Domain.Model;
using NX_lims_Softlines_Command_System.src.Application.Contract.DTOs.StandardPdfContext;
using NX_lims_Softlines_Command_System.src.Application.Interface.StandardPdfContext;
using NX_lims_Softlines_Command_System.src.Domain.Share;
using NX_lims_Softlines_Command_System.src.Infrastructure.Data.Persistence;

namespace NX_lims_Softlines_Command_System.src.Web_API;

/// <summary>
/// Standard PDF API — /api/StandardPdf。
/// 列表按标准分组；上传/编辑时从当前登录令牌解析登录人写入上传/编辑字段。
/// </summary>
[ApiController]
[Route("api/[controller]")]
public class StandardPdfController : ControllerBase
{
    private readonly IStandardPdfService _standardPdfService;
    private readonly dbContext _db;
    private readonly LabDbContextSec _legacyDb;

    public StandardPdfController(IStandardPdfService standardPdfService, dbContext db, LabDbContextSec legacyDb)
    {
        _standardPdfService = standardPdfService;
        _db = db;
        _legacyDb = legacyDb;
    }

    /// <summary>标准 PDF 列表（一行一个标准，带全部版本）。</summary>
    [HttpGet("list")]
    public Task<Result<List<StandardPdfStandardDto>>> GetList([FromQuery] string? keyword, CancellationToken ct)
        => _standardPdfService.GetListAsync(keyword, ct);

    /// <summary>上传某个标准的新版本 PDF。</summary>
    [HttpPost("upload")]
    [RequestSizeLimit(200L * 1024 * 1024)]
    [RequestFormLimits(MultipartBodyLengthLimit = 200L * 1024 * 1024)]
    public async Task<Result<StandardPdfVersionDto>> Upload([FromForm] UploadStandardPdfDto dto, CancellationToken ct)
    {
        var actor = await ResolveActorAsync(ct);
        return await _standardPdfService.UploadAsync(dto, actor, ct);
    }

    /// <summary>编辑版本信息或替换 PDF。</summary>
    [HttpPut("update/{id:guid}")]
    [RequestSizeLimit(200L * 1024 * 1024)]
    [RequestFormLimits(MultipartBodyLengthLimit = 200L * 1024 * 1024)]
    public async Task<Result<StandardPdfVersionDto>> Update(Guid id, [FromForm] UpdateStandardPdfDto dto, CancellationToken ct)
    {
        var actor = await ResolveActorAsync(ct);
        return await _standardPdfService.UpdateAsync(id, dto, actor, ct);
    }

    /// <summary>内嵌浏览 PDF（inline）。</summary>
    [HttpGet("view/{id:guid}")]
    public async Task<IActionResult> View(Guid id, CancellationToken ct)
    {
        var result = await _standardPdfService.GetFileAsync(id, ct);
        if (result.IsFailure || result.Value == null)
            return NotFound(new { success = false, message = result.Error });

        var file = result.Value;
        Response.Headers["Content-Disposition"] =
            $"inline; filename*=UTF-8''{Uri.EscapeDataString(file.FileName)}";

        return PhysicalFile(file.PhysicalPath, file.ContentType, enableRangeProcessing: true);
    }

    /// <summary>下载 PDF。</summary>
    [HttpGet("download/{id:guid}")]
    public async Task<IActionResult> Download(Guid id, CancellationToken ct)
    {
        var result = await _standardPdfService.GetFileAsync(id, ct);
        if (result.IsFailure || result.Value == null)
            return NotFound(new { success = false, message = result.Error });

        var file = result.Value;
        return PhysicalFile(
            file.PhysicalPath,
            file.ContentType,
            fileDownloadName: file.FileName,
            enableRangeProcessing: true);
    }

    /// <summary>删除单个 PDF 版本及其文件。</summary>
    [HttpDelete("remove/{id:guid}")]
    public Task<Result> Remove(Guid id, CancellationToken ct)
        => _standardPdfService.DeleteAsync(id, ct);

    /// <summary>删除某个标准下的全部 PDF 版本及文件。</summary>
    [HttpDelete("remove-standard")]
    public Task<Result> RemoveStandard([FromQuery] string standardCode, CancellationToken ct)
        => _standardPdfService.DeleteStandardAsync(standardCode, ct);

    /// <summary>获取某个版本识别出的条款号。</summary>
    [HttpGet("clauses/{versionId:guid}")]
    public Task<Result<List<StandardPdfClauseDto>>> GetClauses(Guid versionId, CancellationToken ct)
        => _standardPdfService.GetClausesAsync(versionId, ct);

    /// <summary>获取某个条款关联的实际案例；未整合时 cases 为空。</summary>
    [HttpGet("clauses/{clauseId:guid}/cases")]
    public Task<Result<StandardPdfClauseCasesDto>> GetClauseCases(Guid clauseId, CancellationToken ct)
        => _standardPdfService.GetClauseCasesAsync(clauseId, ct);

    /// <summary>重新识别某个版本的条款号。</summary>
    [HttpPost("recognize/{versionId:guid}")]
    public Task<Result<List<StandardPdfClauseDto>>> RecognizeClauses(Guid versionId, CancellationToken ct)
        => _standardPdfService.RecognizeClausesAsync(versionId, ct);

    /// <summary>
    /// 解析当前登录人：
    /// 1) 已认证的 User 声明；2) 前端携带的 accessToken（老登录令牌只有 uid，需查 SysUsers 取昵称）；
    /// 3) X-Actor 兜底。返回值写入 uploaded_by / edited_by。
    /// </summary>
    private async Task<string> ResolveActorAsync(CancellationToken ct)
    {
        var claimName = User?.FindFirst("name")?.Value
                        ?? User?.FindFirst(JwtRegisteredClaimNames.Name)?.Value
                        ?? User?.FindFirst(ClaimTypes.Name)?.Value;
        if (!string.IsNullOrWhiteSpace(claimName))
            return await ToDisplayNameAsync(claimName, ct);

        var token = Request.Headers["accessToken"].FirstOrDefault();
        if (string.IsNullOrWhiteSpace(token))
        {
            var authorization = Request.Headers.Authorization.FirstOrDefault();
            if (!string.IsNullOrWhiteSpace(authorization)
                && authorization.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
            {
                token = authorization["Bearer ".Length..].Trim();
            }
        }

        if (!string.IsNullOrWhiteSpace(token))
        {
            try
            {
                var jwt = new JwtSecurityTokenHandler().ReadJwtToken(token);
                var uid = jwt.Claims.FirstOrDefault(c => c.Type == "uid")?.Value;
                if (!string.IsNullOrWhiteSpace(uid))
                {
                    // 老架构登录令牌只有 uid，用户档案在 NX-lims Lab Command Sys.dbo.user
                    try
                    {
                        var legacyUser = await _legacyDb.Users
                            .AsNoTracking()
                            .FirstOrDefaultAsync(u => u.UserId == uid, ct);
                        if (legacyUser != null)
                            return !string.IsNullOrWhiteSpace(legacyUser.NickName)
                                ? legacyUser.NickName
                                : (legacyUser.UserName ?? uid);
                    }
                    catch
                    {
                        // 老库查询失败时继续尝试新用户表/兜底
                    }

                    try
                    {
                        var userById = await _db.SysUsers
                            .AsNoTracking()
                            .FirstOrDefaultAsync(u => u.UserId == uid, ct);
                        if (userById != null)
                            return !string.IsNullOrWhiteSpace(userById.NickName) ? userById.NickName : userById.UserName;
                    }
                    catch
                    {
                        // sys_user 不存在时继续走 X-Actor 兜底
                    }
                }

                var name = jwt.Claims.FirstOrDefault(c => c.Type == "name")?.Value
                           ?? jwt.Claims.FirstOrDefault(c => c.Type == ClaimTypes.Name)?.Value
                           ?? jwt.Claims.FirstOrDefault(c => c.Type == JwtRegisteredClaimNames.UniqueName)?.Value;
                if (!string.IsNullOrWhiteSpace(name))
                    return await ToDisplayNameAsync(name, ct);
            }
            catch
            {
                // 令牌解析失败时继续走 X-Actor 兜底
            }
        }

        var actorHeader = Request.Headers["X-Actor"].FirstOrDefault();
        if (!string.IsNullOrWhiteSpace(actorHeader))
            return actorHeader.Trim();

        return "unknown";
    }

    private async Task<string> ToDisplayNameAsync(string userNameOrId, CancellationToken ct)
    {
        try
        {
            var legacyUser = await _legacyDb.Users
                .AsNoTracking()
                .FirstOrDefaultAsync(u => u.UserName == userNameOrId || u.UserId == userNameOrId, ct);
            if (legacyUser != null && !string.IsNullOrWhiteSpace(legacyUser.NickName))
                return legacyUser.NickName;
        }
        catch
        {
            // 忽略，继续查新用户表
        }

        try
        {
            var user = await _db.SysUsers
                .AsNoTracking()
                .FirstOrDefaultAsync(u => u.UserName == userNameOrId || u.UserId == userNameOrId, ct);
            if (user != null && !string.IsNullOrWhiteSpace(user.NickName))
                return user.NickName;
        }
        catch
        {
            // sys_user 不存在时直接返回原始账号
        }

        return userNameOrId;
    }
}
