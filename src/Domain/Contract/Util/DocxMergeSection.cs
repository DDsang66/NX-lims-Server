namespace NX_lims_Softlines_Command_System.src.Domain.Contract.Util
{
    public sealed class DocxMergeSection
    {
        public required string FilePath { get; init; }
        /// <summary>仅用于日志/诊断，可为空</summary>
        public string? DisplayName { get; init; }

        /// <summary>
        /// 本文档是否继承前一节的布局特征（页眉页脚 + 不分页）。
        ///
        /// 三态语义：
        /// · <c>null</c>（默认）—— 跟随 <see cref="DocxMergeOptions.InheritPreviousSection"/> 的全局设置；
        /// · <c>false</c> —— 不继承：复制本文档自己的页眉页脚，并强制另起一页；
        /// · <c>true</c> —— 继承：不写页眉页脚引用（沿用前一节），用 Continuous 分节符同页继续，
        ///   并在两节之间插入一个空行做视觉分隔。
        ///
        /// 具体哪些文档要继承、哪些不要，由上层调用方决定；合并层只按值执行。
        /// </summary>
        public bool? InheritPreviousSection { get; init; }
    }
}
