using Microsoft.Identity.Client;
using NX_lims_Softlines_Command_System.Domain.Share.Interface;
using NX_lims_Softlines_Command_System.src.Domain.Aggregeates.CheckListContext.ValueObj;
using NX_lims_Softlines_Command_System.src.Domain.Aggregeates.DataSheetBatchContext.ValueObj;
using NX_lims_Softlines_Command_System.src.Domain.Aggregeates.DataSheetContext.Enums;
using NX_lims_Softlines_Command_System.src.Domain.Aggregeates.DataSheetContext.ValueObj;
using NX_lims_Softlines_Command_System.src.Domain.Aggregeates.TestItemContext.ValueObj;
using NX_lims_Softlines_Command_System.src.Domain.Events;
using NX_lims_Softlines_Command_System.src.Domain.Share;
using NX_lims_Softlines_Command_System.src.Infrastructure.Data.Persistence;
using System.Security.Policy;
using System.Threading.Tasks.Dataflow;

namespace NX_lims_Softlines_Command_System.src.Domain.Aggregeates.DataSheetContext
{
    public sealed class DataSheet:AggregateRoot<DataSheetId,Guid>
    {
        /// <summary>
        /// 当前datasheetUrl
        /// </summary>
        public string Url { get; private set; } = string.Empty;

        /// <summary>
        /// 引用模板的url
        /// </summary>
        public string ContactTemplateUrl { get; private set; } = string.Empty;

        /// <summary>
        /// 当前datasheet状态
        /// </summary>
        public DataSheetStatus Status { get; private set; } = DataSheetStatus.Unknown;

        /// <summary>
        /// 当前datasheet创建时间
        /// </summary>
        public DateTime CreateTime { get; private set; }

        /// <summary>
        /// 当前datasheet更新时间
        /// </summary>
        public DateTime? UpdateTime { get; private set; }

        /// <summary>
        /// ReportNumber
        /// </summary>
        public string ReportNumber { get; private set; } = string.Empty;

        // ★ 领域概念：同一 checklistItem 下的第几个文件
        public int ModelIndex { get; private set; }

        // ★ 领域概念：对应 model 的业务唯一键（如 "Seam-A"），来自 model 本身
        public string? ModelKey { get; private set; }

        /// <summary>
        /// 失败原因（仅 Status = Failed 时有值）
        /// </summary>
        public string? ErrorMessage { get; private set; }

        /// <summary>
        /// 已重试次数
        /// </summary>
        public int RetryCount { get; private set; }

        // ★ 领域概念：生成该文件所用的 model 快照（JSON），
        //   用于避免重复调用 modelGenerator；不参与展示
        public string? ModelSnapshot { get; private set; }

        // ★ 新增：编辑器版本号，每次保存成功 +1
        public int EditorVersion { get; private set; }

        // ★ 新增：最后一次 callback 的临时 URL，用于幂等
        public string LastCallbackUrl { get; private set; } = string.Empty;

        /// <summary>
        /// 测试项目
        /// </summary>
        public TestItemId TestItemId { get; private set; }

        /// <summary>
        /// datasheet批次
        /// </summary>
        public DataSheetBatchId BatchId { get; private set; }

        /// <summary>
        /// checklistId
        /// </summary>
        public CheckListId CheckListId { get; private set; }

        /// <summary>
        /// datasheet版本号
        /// </summary>
        public string Version { get; private set; } = string.Empty;

        /// <summary>
        /// 创建datasheet聚合根
        /// </summary>
        /// <param name="checkListId"></param>
        /// <param name="url"></param>
        /// <param name="contactTemplateUrl"></param>
        /// <param name="status"></param>
        /// <param name="reportNumber"></param>
        /// <param name="testItemId"></param>
        /// <param name="version"></param>
        /// <returns></returns>
        public static DataSheet Create(
            CheckListId checkListId,
            string? url,
            string contactTemplateUrl,
            DataSheetStatus status,
            string reportNumber,
            TestItemId testItemId,
            DataSheetBatchId batchId,
            int modelIndex)
        {
            if (modelIndex < 0)
                throw new ArgumentOutOfRangeException(nameof(modelIndex));

            var id = new DataSheetId(Guid.NewGuid());
            var dataSheet = new DataSheet
            {
                Id = id,
                CheckListId = checkListId,
                ContactTemplateUrl = contactTemplateUrl,
                Status = status,
                CreateTime = DateTime.Now,
                ReportNumber = reportNumber,
                TestItemId = testItemId,
                ModelIndex = modelIndex,
                ModelKey = null,
                ModelSnapshot = null,
                BatchId = batchId,
                Version = "v1.0",
                EditorVersion = 1
            };

            if (!string.IsNullOrEmpty(url))
            {
                dataSheet.Url = url;
            }

            return dataSheet;
        }

        /// <summary>
        /// 从持久化层重建聚合根（不触发业务规则，仅用于 ORM 回填）
        /// </summary>
        public static DataSheet Rebuild(
            DataSheetId id,
            CheckListId checkListId,
            DataSheetBatchId batchId,
            TestItemId testItemId,
            string reportNumber,
            string url,
            string contactTemplateUrl,
            DataSheetStatus status,
            int modelIndex,
            string? modelKey,
            string? modelSnapshot,
            string? errorMessage,
            int retryCount,
            string version,
            int editorVersion,
            string? lastCallbackUrl,
            DateTime createTime,
            DateTime? updateTime)
        {
            return new DataSheet
            {
                Id = id,
                CheckListId = checkListId,
                BatchId = batchId,
                TestItemId = testItemId,
                ReportNumber = reportNumber,
                Url = url ?? string.Empty,
                ContactTemplateUrl = contactTemplateUrl,
                Status = status,
                ModelIndex = modelIndex,
                ModelKey = modelKey,
                ModelSnapshot = modelSnapshot,
                ErrorMessage = errorMessage,
                RetryCount = retryCount,
                EditorVersion = editorVersion,
                LastCallbackUrl = lastCallbackUrl ?? string.Empty,
                Version = version,
                CreateTime = createTime,
                UpdateTime = updateTime,

            };
        }

        /// <summary>
        /// 任务被展开时，把对应 model 的业务标识与快照绑定到本聚合根。
        /// 只允许在 Pending 状态下绑定一次，避免重复覆盖。
        /// </summary>
        public void BindModel(string modelKey, string modelSnapshotJson)
        {
            if (Status != DataSheetStatus.Pending && Status != DataSheetStatus.Generating)
                throw new InvalidOperationException($"Cannot bind model when status is {Status}");

            if (string.IsNullOrWhiteSpace(modelKey))
                throw new ArgumentException("modelKey is required", nameof(modelKey));

            ModelKey = modelKey;
            ModelSnapshot = modelSnapshotJson;
            UpdateTime = DateTime.UtcNow;
        }

        /// <summary>
        /// 生成阶段回写本任务实际使用的模板 URL。
        ///
        /// 建任务时写入的 ContactTemplateUrl 只是请求阶段的粗值 —— 那时拿不到 ConditionPool,
        /// 无法按完整条件选模板。真实模板由 DataSheetModelGenerator 按完整 runtimeConditions
        /// 选出并写进 DataSheetModel.TemplateUrl, 此处把它同步回聚合根, 保证重试与查询时数据一致。
        ///
        /// 幂等: 与当前值相同时直接返回, 不刷新 UpdateTime。
        /// </summary>
        /// <param name="templateUrl">要回写的模板相对路径(来自 DataSheetModel.TemplateUrl)</param>
        /// <exception cref="InvalidOperationException">当前状态既不是 Pending 也不是 Generating 时抛出</exception>
        /// <exception cref="ArgumentException">templateUrl 为 null 或空白时抛出</exception>
        public void BindTemplate(string templateUrl)
        {
            if (Status != DataSheetStatus.Pending && Status != DataSheetStatus.Generating)
                throw new InvalidOperationException($"Cannot bind template when status is {Status}");

            if (string.IsNullOrWhiteSpace(templateUrl))
                throw new ArgumentException("templateUrl is required", nameof(templateUrl));

            // 幂等: 同值不产生副作用, 避免重试时重复刷新 UpdateTime
            if (string.Equals(ContactTemplateUrl, templateUrl, StringComparison.Ordinal))
                return;

            ContactTemplateUrl = templateUrl;
            UpdateTime = DateTime.UtcNow;
        }

        /// <summary>
        /// 标记datasheet为待处理
        /// </summary>
        public void MarkPending()
        {
            Status = DataSheetStatus.Pending;
            UpdateTime = DateTime.Now;
            // ErrorMessage 可以清掉，也可以保留
            ErrorMessage = null;
        }

        /// <summary>
        /// 标记datasheet为生成中
        /// </summary>
        public void MarkGenerating()
        {
            Status = DataSheetStatus.Generating;

            UpdateTime = DateTime.Now;
        }

        /// <summary>
        /// 标记datasheet为生成成功
        /// </summary>
        /// <param name="fileUrl"></param>
        public void MarkSuccess(string fileUrl)
        {
            Status = DataSheetStatus.Created;
            Url = fileUrl;
            ErrorMessage = null;
            UpdateTime = DateTime.Now;
        }

        /// <summary>
        /// 标记datasheet为生成失败
        /// </summary>
        /// <param name="error"></param>
        /// <param name="retryable"></param>
        public void MarkFailed(string error, bool retryable)
        {
            Status = DataSheetStatus.Failed;
            ErrorMessage = error;
            if (retryable) RetryCount++;
            UpdateTime = DateTime.UtcNow;
        }

        /// <summary>
        /// 标记为已保存
        /// </summary>
        public void MarkSaved(string url)
        {
            if (Status is DataSheetStatus.Completed or DataSheetStatus.Approved or DataSheetStatus.Released)
                throw new InvalidOperationException("已完成/已审核/已发布的数据单不能通过保存回调修改状态");

            Status = DataSheetStatus.InProgress;

            var now = DateTime.UtcNow;

            // ★ UpdateTime 是 DateTime?，null 时直接赋值
            if (UpdateTime.HasValue && now <= UpdateTime.Value)
                now = UpdateTime.Value.AddTicks(1);

            UpdateTime = now;
            EditorVersion += 1;
            LastCallbackUrl = url;
        }

        /// <summary>
        /// 标记为已计算（自动计算成功落盘后调用）。
        /// 只递增版本号与更新时间，不改变单据状态。
        /// </summary>
        public void MarkCalculated()
        {
            if (Status is DataSheetStatus.Completed or DataSheetStatus.Approved or DataSheetStatus.Released)
                throw new InvalidOperationException("已完成/已审核/已发布的数据单不能重新计算");

            var now = DateTime.UtcNow;

            // ★ UpdateTime 是 DateTime?，null 时直接赋值
            if (UpdateTime.HasValue && now <= UpdateTime.Value)
                now = UpdateTime.Value.AddTicks(1);

            UpdateTime = now;
            EditorVersion += 1;
        }

        /// <summary>
        /// 标记为处理完成
        /// </summary>
        public void MarkDone()
        {
            if (Status != DataSheetStatus.InProgress)
                throw new InvalidOperationException($"只有进行中的数据单才能标记完成，当前状态: {Status}");

            Status = DataSheetStatus.Completed;

            var now = DateTime.UtcNow;

            // ★ UpdateTime 是 DateTime?，null 时直接赋值
            if (UpdateTime.HasValue && now <= UpdateTime.Value)
                now = UpdateTime.Value.AddTicks(1);

            UpdateTime = now;
            EditorVersion += 1;

            //领域事件，通知对应的checklistItem触发检测自身状态
            new DataSheetCompletedEvent(Id, CheckListId, TestItemId, UpdateTime!.Value, EditorVersion).Register();
        }

        /// <summary>
        /// 撤回已完成状态，回到进行中（仅 Completed 允许撤回）。
        /// 递增版本号与更新时间，并注册 DataSheetReopenedEvent 以便回退 ChecklistItem 状态。
        /// </summary>
        public void Reopen()
        {
            if (Status is DataSheetStatus.Approved or DataSheetStatus.Released)
                throw new InvalidOperationException("已审核/已发布的数据单不能撤回");

            if (Status != DataSheetStatus.Completed)
                throw new InvalidOperationException("只有已完成的数据单才能撤回");

            Status = DataSheetStatus.InProgress;

            var now = DateTime.UtcNow;

            // ★ UpdateTime 是 DateTime?，null 时直接赋值
            if (UpdateTime.HasValue && now <= UpdateTime.Value)
                now = UpdateTime.Value.AddTicks(1);

            UpdateTime = now;
            EditorVersion += 1;

            new DataSheetReopenedEvent(Id, CheckListId, TestItemId, UpdateTime!.Value, EditorVersion).Register();
        }

        /// <summary>
        /// 标记为已审核：只允许 Completed → Approved。
        /// </summary>
        public void MarkApproved()
        {
            if (Status != DataSheetStatus.Completed)
                throw new InvalidOperationException("只有已完成的数据单才能批准");

            Status = DataSheetStatus.Approved;
            ErrorMessage = null;

            var now = DateTime.UtcNow;

            // ★ UpdateTime 是 DateTime?，null 时直接赋值
            if (UpdateTime.HasValue && now <= UpdateTime.Value)
                now = UpdateTime.Value.AddTicks(1);

            UpdateTime = now;
            EditorVersion += 1;

            new DataSheetApprovedEvent(Id, CheckListId, TestItemId, UpdateTime!.Value, EditorVersion).Register();
        }

        /// <summary>
        /// 标记为已发布：只允许 Approved → Released。
        /// </summary>
        public void MarkReleased()
        {
            if (Status != DataSheetStatus.Approved)
                throw new InvalidOperationException("只有已批准的数据单才能发布");

            Status = DataSheetStatus.Released;
            ErrorMessage = null;

            var now = DateTime.UtcNow;

            if (UpdateTime.HasValue && now <= UpdateTime.Value)
                now = UpdateTime.Value.AddTicks(1);

            UpdateTime = now;
            EditorVersion += 1;
        }

        /// <summary>
        /// 标记为已拒绝：任意状态均可拒绝，必须提供拒绝原因。
        /// 原因暂存于 ErrorMessage（该列当前同时承担 Failed 错误信息与 Rejected 原因）。
        /// </summary>
        public void MarkRejected(string reason)
        {
            if (string.IsNullOrWhiteSpace(reason))
                throw new ArgumentException("拒绝原因不能为空", nameof(reason));

            Status = DataSheetStatus.Rejected;
            ErrorMessage = reason.Trim();

            var now = DateTime.UtcNow;

            if (UpdateTime.HasValue && now <= UpdateTime.Value)
                now = UpdateTime.Value.AddTicks(1);

            UpdateTime = now;
            EditorVersion += 1;
        }
    }
}
