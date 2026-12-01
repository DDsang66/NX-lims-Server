namespace NX_lims_Softlines_Command_System.src.Domain.Contract.Util
{
    /// <summary>
    /// 洗后尺寸附表（DIM_001）的处理结果。
    ///
    /// 放在 Domain.Contract.Util 而不是 Application：该结果需要同时被应用层（组装书签字典）
    /// 与 Infrastructure 层（写入 Word）引用，放在任一侧都会造成反向依赖。
    /// </summary>
    /// <param name="RetainMarker">保留哪张表的识别标记（表格第 3 行标题文字）。</param>
    /// <param name="RemoveMarker">要删除的那张表的识别标记。</param>
    /// <param name="Values">书签名 → 文本，直接交给 <c>BookmarkReplacer</c> 写入。</param>
    public sealed record AppendixBookmarkResult(
        string RetainMarker,
        string RemoveMarker,
        IReadOnlyDictionary<string, string> Values)
    {
        /// <summary>织物区块的识别标记（表格第 3 行标题文字）。</summary>
        public const string FabricMarker = "Washing-Fabric";

        /// <summary>服装区块的识别标记（表格第 3 行标题文字）。</summary>
        public const string GarmentMarker = "Washing-Garment";

        /// <summary>Fabric 区块起始标记书签（其所在段落即区块起点）。</summary>
        public const string FabricBlockStart = "Annex_fabric_start";

        /// <summary>Fabric 区块结束标记书签（其所在段落即区块终点）。</summary>
        public const string FabricBlockEnd = "Annex_fabric_end";

        /// <summary>Garment 区块起始标记书签。</summary>
        public const string GarmentBlockStart = "Annex_garment_start";

        /// <summary>Garment 区块结束标记书签。</summary>
        public const string GarmentBlockEnd = "Annex_garment_end";
    }
}
