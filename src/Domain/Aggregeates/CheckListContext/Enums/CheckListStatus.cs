namespace NX_lims_Softlines_Command_System.src.Domain.Aggregeates.CheckListContext.Enums
{
    /// <summary>
    /// CheckList / CheckListItem 生命周期状态。
    /// 与 DataSheetStatus 的生命周期状态保持同名同值（不含 DataSheet 生成期状态
    /// Pending/Generating/Failed/Unknown）。
    /// </summary>
    public enum CheckListStatus
    {
        /// <summary>创建（尚未开始处理）</summary>
        Created = 1,

        /// <summary>进行中</summary>
        InProgress = 2,

        /// <summary>已拒绝</summary>
        Rejected = 3,

        /// <summary>已完成</summary>
        Completed = 4,

        /// <summary>已发布</summary>
        Released = 5,

        /// <summary>已批准</summary>
        Approved = 9
    }
}
