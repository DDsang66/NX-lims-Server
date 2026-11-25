using NX_lims_Softlines_Command_System.src.Application.Contract.DTOs.MmtContext;
using NX_lims_Softlines_Command_System.src.Domain.Contract.Util;
using NX_lims_Softlines_Command_System.src.Domain.Share;

namespace NX_lims_Softlines_Command_System.src.Application.Interface.MmtContext;

/// <summary>MMT 测试记录应用服务（计算 / 保存 / 查询 / 删除）。</summary>
public interface IMmtTestAppService
{
    /// <summary>原始曲线 → 逐试样 10 项指标, 不落库。</summary>
    Task<Result<MmtComputeResultDto>> ComputeAsync(MmtComputeRequestDto dto, CancellationToken ct);

    /// <summary>保存一次测试：头 + 试样 + 曲线（同一事务）。返回详情。</summary>
    Task<Result<MmtRecordDetailDto>> SaveAsync(MmtSaveRecordRequestDto dto, CancellationToken ct);

    /// <summary>分页列表（关键字匹配记录名 / 布料 / 样品号）。</summary>
    Task<Result<PagedResult<MmtRecordListItemDto>>> GetPagedAsync(
        string? keyword, int pageNum, int pageSize, CancellationToken ct);

    /// <summary>详情：试样 + 现算统计行 + 评级。</summary>
    Task<Result<MmtRecordDetailDto>> GetDetailAsync(Guid id, CancellationToken ct);

    /// <summary>曲线（可指定试样、可等间隔抽稀）。</summary>
    Task<Result<List<MmtCurveDto>>> GetCurveAsync(
        Guid id, int? specimenNo, int? maxPoints, CancellationToken ct);

    /// <summary>硬删除（曲线 → 试样 → 记录头）。</summary>
    Task<Result> DeleteAsync(Guid id, CancellationToken ct);
}
