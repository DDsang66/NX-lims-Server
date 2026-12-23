using Microsoft.EntityFrameworkCore;
using NX_lims_Softlines_Command_System.src.Application.Contract.DTOs.PhysicalWeightContext;
using NX_lims_Softlines_Command_System.src.Application.Interface.PhysicalWeightContext;
using NX_lims_Softlines_Command_System.src.Domain.Aggregeates.CheckListContext.Enums;
using NX_lims_Softlines_Command_System.src.Domain.Share;
using NX_lims_Softlines_Command_System.src.Domain.Share.DependencyInject;
using NX_lims_Softlines_Command_System.src.Infrastructure.Data.Persistence;

namespace NX_lims_Softlines_Command_System.src.Application.Service.PhysicalWeightContext;

/// <summary>
/// 克重页「系统单」读取服务 — 数据来自新审单链路（check_list / check_list_item），
/// 只取已审完（InProgress）且包含克重/条重检测项的清单。
/// </summary>
public class PhysicalWeightSystemOrderService : IPhysicalWeightSystemOrderService, IScopedDependency
{
    /// <summary>克重页对应的检测项：CON_001 克重/米重、CON_009 条重</summary>
    private static readonly string[] WeightTestItemIds = { "CON_001", "CON_009" };

    private readonly dbContext _db;

    public PhysicalWeightSystemOrderService(dbContext db)
    {
        _db = db;
    }

    public async Task<Result<List<PhysicalWeightSystemOrderDto>>> GetSystemOrdersAsync(CancellationToken ct)
    {
        var inProgress = (byte)CheckListStatus.InProgress;

        var rows = await _db.CheckLists.AsNoTracking()
            .Where(c => c.Status == inProgress
                        && c.OrderId != null
                        && c.OrderId != ""
                        && _db.CheckListItems.Any(i => i.CheckListId == c.CheckListId
                            && i.TestItemId != null
                            && WeightTestItemIds.Contains(i.TestItemId)))
            .OrderByDescending(c => c.CreatedTime)
            .Select(c => new PhysicalWeightSystemOrderDto
            {
                ReportNumber = c.OrderId!,
                CheckListId = c.CheckListId,
                CreatedTime = c.CreatedTime
            })
            .ToListAsync(ct);

        // 同一报告号可能对应多张清单：按创建时间倒序后取最新一张
        var result = rows
            .GroupBy(r => r.ReportNumber)
            .Select(g => g.First())
            .OrderByDescending(x => x.CreatedTime)
            .ToList();

        return Result<List<PhysicalWeightSystemOrderDto>>.Ok(result);
    }
}
