using MediatR;
using NX_lims_Softlines_Command_System.src.Application.Interface;
using NX_lims_Softlines_Command_System.src.Domain.Aggregeates.CheckListContext.ValueObj;
using NX_lims_Softlines_Command_System.src.Domain.Events;

namespace NX_lims_Softlines_Command_System.src.Application.EventHandler
{
    /// <summary>
    /// 数据单撤回后按当前 DataSheet 状态重新汇总 ChecklistItem / CheckList 状态。
    /// 与 Completed / Approved handler 共用同一套联级规则，避免事件乱序导致误回退。
    /// </summary>
    public class DataSheetReopenedEventHandler : INotificationHandler<DataSheetReopenedEvent>
    {
        private readonly ICheckListStatusSyncService _syncService;

        public DataSheetReopenedEventHandler(ICheckListStatusSyncService syncService)
        {
            _syncService = syncService;
        }

        public Task Handle(DataSheetReopenedEvent notification, CancellationToken ct)
            => _syncService.SyncFromDataSheetsAsync(
                new CheckListId(notification.CheckListId),
                notification.TestItemId,
                ct);
    }
}
