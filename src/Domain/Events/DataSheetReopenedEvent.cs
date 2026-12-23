using NX_lims_Softlines_Command_System.src.Domain.Aggregeates.DataSheetContext.ValueObj;
using NX_lims_Softlines_Command_System.src.Domain.Contract.Util;
using NX_lims_Softlines_Command_System.src.Domain.Share;
using NX_lims_Softlines_Command_System.src.Domain.Share.Interface;
using System.Text.Json;

namespace NX_lims_Softlines_Command_System.src.Domain.Events
{
    /// <summary>
    /// DataSheet 从 Completed 撤回为 InProgress。
    /// 下游需将该 TestItem 对应的 ChecklistItem 状态回退为进行中。
    /// </summary>
    public sealed record DataSheetReopenedEvent : DomainEvent<Guid>
    {
        /// <summary>关联的 ChecklistItem 业务键。</summary>
        public string TestItemId { get; init; }

        /// <summary>关联的 Checklist 业务键。</summary>
        public Guid CheckListId { get; init; }

        /// <summary>撤回时间。</summary>
        public DateTime ReopenedAt { get; init; }

        /// <summary>撤回时的版本号。</summary>
        public int EditorVersion { get; init; }

        public DataSheetReopenedEvent(
            IAggregateRootId<Guid> dataSheetId,
            Guid checkListId,
            string testItemId,
            DateTime reopenedAt,
            int editorVersion)
            : base(dataSheetId)
        {
            CheckListId = checkListId;
            TestItemId = testItemId;
            ReopenedAt = reopenedAt;
            EditorVersion = editorVersion;
        }

        public override string SerializeData()
            => JsonSerializer.Serialize(new
            {
                CheckListId,
                TestItemId,
                ReopenedAt,
                EditorVersion
            });

        public static IDomainEvent FromPayload(OutboxPayload payload)
        {
            var data = JsonSerializer.Deserialize<DataShape>(payload.Data)
                ?? throw new InvalidOperationException("DataSheetReopenedEvent.Data 解析失败");

            var id = new DataSheetId(Guid.Parse(payload.AggregateRootId));

            return new DataSheetReopenedEvent(
                id,
                data.CheckListId,
                data.TestItemId,
                data.ReopenedAt,
                data.EditorVersion)
            {
                EventId = payload.EventId,
                OccurredOn = payload.OccurredOn
            };
        }

        private sealed record DataShape(Guid CheckListId, string TestItemId, DateTime ReopenedAt, int EditorVersion);
    }
}
