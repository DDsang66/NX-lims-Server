namespace NX_lims_Softlines_Command_System.src.Domain.Contract.Util
{
    public sealed class DocxMergeOptions
    {
        /// <summary>是否覆盖已存在的输出文件</summary>
        public bool OverwriteOutput { get; init; } = true;

        /// <summary>
        /// 追加子文档时是否继承前一节的布局特征。
        ///
        /// 默认 false（保守，不改变源文档特征）：
        /// · 复制子文档自己的页眉页脚；
        /// · 强制另起一页（NextPage）。
        ///
        /// 置 true 时：
        /// · 不写页眉页脚引用 → Word 按分节规则继承前一节的页眉页脚；
        /// · 分节符用 Continuous（同页继续），并在两节之间插入一个空行做视觉分隔。
        ///
        /// 注意：本项只影响页眉页脚与分页，不影响 PageSize / PageMargin
        ///（后两者始终克隆源文档自身的设置）。
        /// </summary>
        public bool InheritPreviousSection { get; init; } = false;

        /// <summary>
        /// 继承前一节时，删除子文档正文第一个表格的前 N 行（用于去掉与前一节重复的报告号表头）。
        ///
        /// 默认 0 = 不删除。
        /// **仅在 <see cref="InheritPreviousSection"/> 为 true 时生效**；非继承模式下本项被忽略。
        ///
        /// 异常情况不阻断合并：正文没有表格或表格行数不足时只记 WARN 日志，不影响合并结果。
        /// </summary>
        public int TrimLeadingTableRows { get; init; } = 0;

        /// <summary>追加新节时的分节符类型</summary>
        public SectionBreakType DefaultSectionBreak { get; init; } = SectionBreakType.NextPage;

        /// <summary>是否在合并完成后输出 document.xml 等调试信息（仅诊断用）</summary>
        public bool DumpXmlForDiagnostics { get; init; } = false;

        /// <summary>调试 XML 输出目录，为空则写 Console</summary>
        public string? DumpDirectory { get; init; }
    }

    public enum SectionBreakType
    {
        NextPage,
        Continuous,
        EvenPage,
        OddPage
    }
}
