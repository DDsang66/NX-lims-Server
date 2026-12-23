using NX_lims_Softlines_Command_System.src.Application.Interface;
using NX_lims_Softlines_Command_System.src.Domain.Aggregeates.CheckListContext.Enums;
using NX_lims_Softlines_Command_System.src.Domain.Aggregeates.CheckListContext.ValueObj;
using NX_lims_Softlines_Command_System.src.Domain.Aggregeates.DataSheetContext.Enums;
using NX_lims_Softlines_Command_System.src.Domain.Contract.Repository;
using NX_lims_Softlines_Command_System.src.Domain.Share.DependencyInject;
using NX_lims_Softlines_Command_System.src.Domain.Share.Interface;

namespace NX_lims_Softlines_Command_System.src.Application.Service.CheckListContext
{
    /// <summary>
    /// DataSheet → ChecklistItem → CheckList 状态联级同步。
    ///
    /// 汇总规则（仅当该 TestItem 下所有 DataSheet 达到统一口径才变更）：
    /// - 全部 Rejected → ChecklistItem = Rejected
    /// - 全部 Released → ChecklistItem = Released
    /// - 全部 Approved/Released → ChecklistItem = Approved
    /// - 全部 Completed/Approved/Released → ChecklistItem = Completed
    /// - 其他混合态 → ChecklistItem 回退为 InProgress
    /// （状态名/数值与 DataSheet 生命周期对齐：Created=1, InProgress=2, Rejected=3, Completed=4, Released=5, Approved=9）
    ///
    /// CheckList 状态由 CheckList.RecalculateStatus() 按所有 item 再推导。
    /// </summary>
    public class CheckListStatusSyncService : ICheckListStatusSyncService, IScopedDependency
    {
        private readonly IDataSheetRepository _dataSheetRepository;
        private readonly ICheckListRepository _checkListRepository;
        private readonly IUnitOfWork _unitOfWork;

        public CheckListStatusSyncService(
            IDataSheetRepository dataSheetRepository,
            ICheckListRepository checkListRepository,
            IUnitOfWork unitOfWork)
        {
            _dataSheetRepository = dataSheetRepository;
            _checkListRepository = checkListRepository;
            _unitOfWork = unitOfWork;
        }

        public async Task SyncFromDataSheetsAsync(CheckListId checkListId, string testItemId, CancellationToken ct)
        {
            if (string.IsNullOrWhiteSpace(testItemId)) return;

            var sheets = await _dataSheetRepository.GetByCheckListIdAsync(checkListId, ct);
            var itemSheets = sheets
                .Where(s => string.Equals(s.TestItemId.Value, testItemId, StringComparison.Ordinal))
                .ToList();

            if (itemSheets.Count == 0) return;

            var statuses = itemSheets.Select(s => s.Status).ToList();
            CheckListStatus target;

            if (statuses.All(s => s == DataSheetStatus.Rejected))
            {
                target = CheckListStatus.Rejected;
            }
            else if (statuses.All(s => s == DataSheetStatus.Released))
            {
                target = CheckListStatus.Released;
            }
            else if (statuses.All(s => s is DataSheetStatus.Approved or DataSheetStatus.Released))
            {
                target = CheckListStatus.Approved;
            }
            else if (statuses.All(s => s is DataSheetStatus.Completed or DataSheetStatus.Approved or DataSheetStatus.Released))
            {
                target = CheckListStatus.Completed;
            }
            else
            {
                target = CheckListStatus.InProgress;
            }

            var checklist = await _checkListRepository.GetByIdAsync(checkListId, ct);
            if (checklist == null) return;

            checklist.SetItemStatus(testItemId, target);

            await _checkListRepository.UpdateAsync(checklist, ct);
            await _unitOfWork.SaveChangesAsync(ct);
        }
    }
}
