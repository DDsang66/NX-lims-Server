namespace NX_lims_Softlines_Command_System.src.Application.Contract.DTOs.LabScheduleContext
{
    /// <summary>
    /// 合并时选中的一个 DataSheet 文档。
    ///
    /// 存在的意义是把「选哪个文档」与「这个文档要不要带自己的页眉页脚」绑在一起传下来，
    /// 使合并层能按单个文档粒度处理，而不必依赖全局开关。
    /// </summary>
    public record MergeDataSheetItemDto
    {
        /// <summary>
        /// DataSheet 的相对 WebRoot 路径（沿用前端原来的传法）。
        /// </summary>
        public string Url { get; set; } = string.Empty;

        /// <summary>
        /// 本文档是否继承前一节的页眉页脚并同页继续。
        ///
        /// 三态语义：
        /// · null（默认，前端不传）—— 跟随全局设置（当前默认：不继承 + 另起一页）；
        /// · false —— 不继承：保留本文档自己的页眉页脚，另起一页；
        /// · true —— 继承前一节：与上一份文档共用页眉页脚、同页继续排版，
        ///   两节之间会自动插入一个空行做视觉分隔。
        /// </summary>
        public bool? InheritPreviousSection { get; set; }
    }
}
