using MediatR;
using NX_lims_Softlines_Command_System.src.Application.Interface;
using NX_lims_Softlines_Command_System.src.Domain.Aggregeates.CheckListContext.ValueObj;
using NX_lims_Softlines_Command_System.src.Domain.Events;

namespace NX_lims_Softlines_Command_System.src.Application.EventHandler
{
    public class DataSheetCompletedEventHandler : INotificationHandler<DataSheetCompletedEvent>
    {
        private readonly ICheckListStatusSyncService _syncService;

        public DataSheetCompletedEventHandler(ICheckListStatusSyncService syncService)
        {
            _syncService = syncService;
        }

        public Task Handle(DataSheetCompletedEvent notification, CancellationToken ct)
            => _syncService.SyncFromDataSheetsAsync(
                new CheckListId(notification.CheckListId),
                notification.TestItemId,
                ct);
    }
}
