using NX_lims_Softlines_Command_System.src.Domain.Aggregeates.CheckListContext.Enums;
using NX_lims_Softlines_Command_System.src.Domain.Aggregeates.CheckListContext.ValueObj;
using NX_lims_Softlines_Command_System.src.Domain.Aggregeates.OrderContext.ValueObj;
using NX_lims_Softlines_Command_System.src.Domain.Aggregeates.ParamEngineContext.StandardFamilyContext.ValueObj;
using NX_lims_Softlines_Command_System.src.Domain.Aggregeates.TestItemContext.ValueObj;
using NX_lims_Softlines_Command_System.src.Domain.Share;
using NX_lims_Softlines_Command_System.src.Infrastructure.Data.Persistence;

namespace NX_lims_Softlines_Command_System.src.Domain.Aggregeates.CheckListContext
{
    public sealed class CheckList: AggregateRoot<CheckListId,Guid>
    {
        /// <summary>
        /// 关联申请单Id
        /// </summary>
        public OrderId? OderId { get; private set; }

        /// <summary>
        /// 测试清单中的测试项
        /// </summary>
        //public IReadOnlyList<CheckListItem> Items { get; private set; }
        private readonly List<CheckListItem> _items = new();
        public IReadOnlyCollection<CheckListItem> Items => _items.AsReadOnly();

        /// <summary>
        /// 创建时间
        /// </summary>
        public DateTime CreatedTime { get; private set; } = DateTime.Now;

        /// <summary>
        /// 备注
        /// </summary>
        public string? Remark { get; private set; } = string.Empty;

        /// <summary>
        /// 测试清单状态
        /// </summary>
        public CheckListStatus Status { get; private set; } = CheckListStatus.Created;

        /// <summary>
        /// 创建测试清单
        /// </summary>
        /// <param name="orderIds"></param>
        /// <param name="items"></param>
        /// <param name="remark"></param>
        /// <returns></returns>
        /// <exception cref="ArgumentNullException"></exception>
        public static CheckList Create(
            OrderId? orderId,
            IReadOnlyList<CheckListItem> items,
            string? remark)
        {
            var id = new CheckListId(Guid.NewGuid());

            if (items == null || items.Count == 0)
                throw new ArgumentNullException("items");

            foreach (var item in items)
            {
                item.BindToCheckList(id);
            }

            var c = new CheckList
             {
                 Id = id,
                 Status = CheckListStatus.Created,
                 CreatedTime = DateTime.Now,
                 Remark = remark
             };

            c._items.AddRange(items);

            if (orderId != null)
            {
                c.OderId = orderId;
            }

            return c;
        }

        /// <summary>
        /// 重建测试清单
        /// </summary>
        /// <param name="id"></param>
        /// <param name="orderIds"></param>
        /// <param name="items"></param>
        /// <param name="CreatedTime"></param>
        /// <param name="remark"></param>
        /// <returns></returns>
        public static CheckList Reconstitute(
            CheckListId id,
            OrderId orderId,
            IReadOnlyList<CheckListItem> items,
            DateTime CreatedTime,
            CheckListStatus status,
            string? remark) 
        {
            var c = new CheckList
            {
                Id = id,
                Remark = remark,
                Status = status,
                CreatedTime = CreatedTime,
            };

            c._items.AddRange(items);

            if (orderId != null)
            {
                c.OderId = orderId;
            }

            

            return c;
        }

        /// <summary>
        /// 更新测试清单（更新备注及测试项）
        /// </summary>
        /// <param name="newItems">新的测试项集合</param>
        /// <param name="remark">新的备注</param>
        /// <exception cref="InvalidOperationException">当清单状态不允许更新时抛出</exception>
        /// <exception cref="ArgumentNullException">当测试项为空时抛出</exception>
        public void Update(IReadOnlyList<CheckListItem> newItems, string? remark)
        {
            // 1. 状态守卫：已完成或进行中的清单通常不允许被随意更新
            if (Status == CheckListStatus.Completed || Status == CheckListStatus.InProgress)
            {
                throw new InvalidOperationException($"当前清单状态为 {Status}，不允许更新！");
            }

            // 2. 业务规则校验：测试项不能为空
            if (newItems == null || newItems.Count == 0)
                throw new ArgumentNullException(nameof(newItems), "测试清单至少需要包含一个测试项");

            // 3. 更新属性，保持聚合根内部一致性
            Remark = remark;

            // 4. 维护聚合根与内部实体的关联关系
            foreach (var item in newItems)
            {
                item.BindToCheckList(Id); // 确保所有的测试项都归属于当前清单
            }

            _items.Clear();
            _items.AddRange(newItems);

            // 5. (可选) 如果领域事件存在，可以触发清单更新事件
            // AddDomainEvent(new CheckListUpdatedEvent(Id));
        }


        /// <summary>
        /// 更新测试项的参数计算结果（领域行为）
        /// </summary>
        /// <param name="itemParamsDict">Key: CheckListItem的Id, Value: 该Item的测点参数字典</param>
        public void UpdateItemParameters(Dictionary<Guid, IReadOnlyDictionary<string, ParamSet?>> itemParamsDict)
        {
            // 1. 状态守卫
            if (Status == CheckListStatus.Completed)
            {
                throw new InvalidOperationException("已完成的清单不允许重新计算/更新参数");
            }

            // 2. 遍历当前清单的测试项，将计算结果更新进去
            foreach (var item in Items)
            {
                if (itemParamsDict.TryGetValue(item.Id, out var paramsForItem))
                {
                    // 调用内部实体的领域方法
                    item.UpdateTestPointParams(paramsForItem);
                }
            }

            // 状态流转：参数计算完成，清单可以进入进行中状态（根据你的业务逻辑调整）
            // ChangeInProcess(); 
        }

        /// <summary>
        /// 删除
        /// </summary>
        public void Delete() { }

        /// <summary>
        /// 审单完成
        /// </summary>
        public void ReviewFinish() 
        {
            //add domain event
        }

        /// <summary>
        /// 暴露测试项目
        /// </summary>
        public IReadOnlyCollection<CheckListItem> GetTestItem() 
        {
            if (Items == null || Items.Count == 0) return null;

            return Items;
        }

        /// <summary>
        /// 更改状态为进行中
        /// </summary>
        public void ChangeInProcess() 
        {
            Status = CheckListStatus.InProgress;
        }

        /// <summary>
        /// 更改状态为已完成
        /// </summary>
        public void ChangeToCompleted()
        {
            Status = CheckListStatus.Completed;
        }

        /// <summary>
        /// 更改状态为已批准
        /// </summary>
        public void ChangeToApproved()
        {
            Status = CheckListStatus.Approved;
        }

        /// <summary>
        /// 更改状态为已发布
        /// </summary>
        public void ChangeToReleased()
        {
            Status = CheckListStatus.Released;
        }

        /// <summary>
        /// 将指定 TestItemId 的 item 标记为 Completed。
        /// 状态机由聚合根自己保证。
        /// </summary>
        public void MarkItemCompleted(string testItemId)
        {
            var item = _items.FirstOrDefault(i => i.TestItemId! == testItemId);

            if (item == null)
            {
                // ★ 不抛异常，允许 Handler 重复调用 / 时序问题
                return;
            }

            item.MarkCompleted();

            // 全部 item 完成 → CheckList 自动完成
            if (_items.All(i => i.Status == CheckListStatus.Completed))
            {
                ChangeToCompleted();
            }
        }

        /// <summary>
        /// 将指定 TestItemId 的 item 状态回退为进行中（DataSheet Reopen 时补偿）。
        /// 若 CheckList 原为 Completed，则同步回退为 InProgress。
        /// </summary>
        public void MarkItemInProgress(string testItemId)
        {
            var item = _items.FirstOrDefault(i => i.TestItemId! == testItemId);

            if (item == null)
            {
                // ★ 不抛异常，允许 Handler 重复调用 / 时序问题
                return;
            }

            item.MarkInProgress();

            if (Status is CheckListStatus.Completed or CheckListStatus.Approved or CheckListStatus.Released)
            {
                ChangeInProcess();
            }
        }

        /// <summary>
        /// 按子 DataSheet 汇总结果设置 ChecklistItem 状态，并重新推导 CheckList 整体状态。
        /// 用于 Approve / Release / Reject / 回退等联级同步。
        /// </summary>
        public void SetItemStatus(string testItemId, CheckListStatus status)
        {
            var item = _items.FirstOrDefault(i => i.TestItemId! == testItemId);
            if (item == null) return;

            item.ChangeStatus(status);
            RecalculateStatus();
        }

        /// <summary>
        /// 按所有 ChecklistItem 状态重新推导 CheckList 状态：
        /// 全部 Rejected → Rejected；全部 Released → Released；
        /// 全部 Approved/Released → Approved；全部 Completed/Approved/Released → Completed；
        /// 其余混合态 → InProgress。
        /// 与 DataSheet → ChecklistItem 的联级规则保持同构。
        /// </summary>
        public void RecalculateStatus()
        {
            if (_items.Count == 0) return;

            if (_items.All(i => i.Status == CheckListStatus.Rejected))
            {
                Status = CheckListStatus.Rejected;
                return;
            }

            if (_items.All(i => i.Status == CheckListStatus.Released))
            {
                Status = CheckListStatus.Released;
                return;
            }

            if (_items.All(i => i.Status is CheckListStatus.Approved or CheckListStatus.Released))
            {
                Status = CheckListStatus.Approved;
                return;
            }

            if (_items.All(i => i.Status is CheckListStatus.Completed
                                or CheckListStatus.Approved
                                or CheckListStatus.Released))
            {
                Status = CheckListStatus.Completed;
                return;
            }

            Status = CheckListStatus.InProgress;
        }

        /// <summary>
        /// 审核标记
        /// </summary>
        /// <param name="testItemId"></param>
        public void MarkItemApproved(string testItemId)
        {
            var item = _items.FirstOrDefault(i => i.TestItemId! == testItemId);

            if (item == null)
            {
                // ★ 不抛异常，允许 Handler 重复调用 / 时序问题
                return;
            }

            item.MarkApproved();
            RecalculateStatus();
        }

    }
}
