using NX_lims_Softlines_Command_System.src.Domain.Aggregeates.CheckListContext.ValueObj;
using NX_lims_Softlines_Command_System.src.Domain.Share.DependencyInject;

namespace NX_lims_Softlines_Command_System.src.Application.Interface
{
    /// <summary>
    /// 按 DataSheet 状态汇总联级更新 ChecklistItem / CheckList 状态。
    /// </summary>
    public interface ICheckListStatusSyncService : IScopedDependency
    {
        /// <summary>
        /// 根据指定 Checklist 下某个 TestItem 对应的全部 DataSheet 状态，
        /// 重新推导 ChecklistItem 状态，并带动 CheckList 状态联级更新。
        /// </summary>
        Task SyncFromDataSheetsAsync(CheckListId checkListId, string testItemId, CancellationToken ct);
    }
}
