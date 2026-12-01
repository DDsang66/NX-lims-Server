using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using Microsoft.Extensions.Logging;
using NX_lims_Softlines_Command_System.src.Application.Contract.DTOs.CheckListContext;
using NX_lims_Softlines_Command_System.src.Domain.Contract.Util;
using NX_lims_Softlines_Command_System.src.Domain.Share.DependencyInject;
using System.Drawing;
using System.Drawing.Imaging;

namespace NX_lims_Softlines_Command_System.src.Infrastructure.TemplateEngine.WordTemplateAdapter
{
    public class CheckListAdapter:IScopedDependency
    {
        /// <summary>日志。</summary>
        private readonly ILogger<CheckListAdapter> _logger;

        /// <summary>
        /// 构造适配器。
        /// </summary>
        /// <param name="logger">日志。</param>
        /// <exception cref="ArgumentNullException">logger 为 null 时抛出。</exception>
        public CheckListAdapter(ILogger<CheckListAdapter> logger)
        {
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        /// <summary>
        /// 异步包装 (保持接口一致性)
        /// </summary>
        /// <param name="filePath">checklist docx 路径。</param>
        /// <param name="model">生成模型。</param>
        /// <param name="barcode">条形码位图，可为 null。</param>
        /// <param name="appendix">洗后尺寸附表处理结果；非 DIM_001 项传 null 即可跳过。</param>
        public async Task FillCheckListAsync(string filePath, CheckListGenerateDto model, Bitmap? barcode = null,
            AppendixBookmarkResult? appendix = null)
        {
            await Task.Run(() => FillCheckList(filePath, model, barcode, appendix));
        }

        /// <summary>
        /// 填充 checklist 文档。
        /// </summary>
        /// <param name="filePath">checklist docx 路径。</param>
        /// <param name="model">生成模型。</param>
        /// <param name="barcode">条形码位图。</param>
        /// <param name="appendix">洗后尺寸附表处理结果；为 null 时整个附表环节跳过。</param>
        public void FillCheckList(string filePath, CheckListGenerateDto model, Bitmap barcode,
            AppendixBookmarkResult? appendix = null) 
        {
            using var doc = WordprocessingDocument.Open(filePath, true);

            FillReportNumber(doc, model.ReportNo ?? "");

            // ==================== 2. 填充条形码 ====================
            if (barcode != null)
            {
                FillBarcode(doc, barcode);
            }

            var mainTable = LocateMainTable(doc)
                ?? throw new InvalidOperationException("Checklist 模板缺少主数据表");

            // 按 TestGroup 分组
            var groups = model.Items
                .GroupBy(x => x.TestGroup ?? "Default")
                .ToList();

            if (!groups.Any())
                throw new InvalidOperationException("Checklist 没有可填充的测试项");

            // 获取模板数据行 (含表头结构)
            var templateRow = GetTemplateDataRow(mainTable)
                ?? throw new InvalidOperationException("Checklist 模板缺少数据行结构");

            // 清除模板行中的示例数据 (保留结构)
            WordEditEngine.ClearRowContent(templateRow);

            // ==================== 1. 先完成所有克隆（此时主表未被填充，保证克隆纯净） ====================
            var clonedTables = new List<Table>();
            for (int i = 1; i < groups.Count; i++)
            {
                WordEditEngine.InsertEmptyParagraphAfterTable(mainTable);
                var clonedTable = WordEditEngine.CloneTableAfter(mainTable);
                clonedTables.Add(clonedTable);
            }

            // ==================== 2. 再进行所有填充 ====================
            // 填充第一组: 主表
            var firstGroup = groups.First();
            FillGroupTable(mainTable, templateRow, firstGroup.Key, firstGroup.ToList(), 1);

            // 填充其余组: 克隆出来的表
            for (int i = 1; i < groups.Count; i++)
            {
                var group = groups[i];
                var clonedTable = clonedTables[i - 1]; // 取出之前克隆好的表

                // 获取克隆表中的数据行 (与模板行结构一致)
                var clonedRow = GetClonedDataRow(clonedTable, templateRow)
                    ?? throw new InvalidOperationException($"克隆表缺少数据行结构 (组: {group.Key})");

                FillGroupTable(clonedTable, clonedRow, group.Key, group.ToList(), i + 1);
            }

            // 洗后尺寸附表（DIM_001）：必须在 Save 之前。
            // appendix 为 null 表示本次检测项不是 DIM_001——模板里这两块都该移除，由方法内部处理。
            FillDimensionalStabilityAppendix(doc, appendix);

            doc.MainDocumentPart?.Document?.Save();
        }


        /// <summary>
        /// 填充单个组别的表格
        /// </summary>
        private void FillGroupTable(Table table, TableRow dataRow, string groupName, List<CheckListResponseItemDto> items, int groupIndex)
        {
            // 如果组名不是 "Default"，更新组标题 (假设表格第一行或某处有组名占位)
            if (groupName != "Default")
            {
                // 查找并更新组名单元格 (可根据实际模板调整)
                UpdateGroupName(table, groupName, groupIndex);
            }

            // 获取当前数据行之后的所有行 (用于扩容)
            var existingRows = table.Elements<TableRow>().ToList();
            int dataRowIndex = existingRows.IndexOf(dataRow);

            // 清除现有数据行 (保留第一行作为模板)
            WordEditEngine.ClearRowContent(dataRow);

            // 如果只有一项, 直接填充模板行
            if (items.Count == 1)
            {
                FillDataRow(dataRow, items[0], 1);
                return;
            }

            // 多项: 先填充第一行, 再克隆追加
            FillDataRow(dataRow, items[0], 1);

            for (int i = 1; i < items.Count; i++)
            {
                var newRow = WordEditEngine.AppendClonedRow(table);
                if (newRow == null)
                    throw new InvalidOperationException($"无法克隆行 (组: {groupName}, 项: {i + 1})");

                FillDataRow(newRow, items[i], i + 1);
            }
        }

        /// <summary>
        /// 填充单行数据
        /// </summary>
        private void FillDataRow(TableRow row, CheckListResponseItemDto item, int index)
        {
            var cells = row.Elements<TableCell>().ToList();

            // 根据模板列顺序填充 (0-based)
            // 假设模板列顺序: Index | TestItem | TestMethod | TestParam | Sample | CuttingMethod | Requirement
            SetCellText(cells, 0, index.ToString());                                    // Index
            SetCellText(cells, 1, item.TestItem);                                      // TestItem
            SetCellText(cells, 2, string.Join(", ", item.Standards ?? Enumerable.Empty<string>())); // TestMethod
            SetCellText(cells, 3, item.Parameter);                                     // TestParam
            SetCellText(cells, 4, string.Join(", ", item.Samples ?? new List<string>())); // Sample
            SetCellText(cells, 5, item.CuttingMethod);                                 // CuttingMethod
            SetCellText(cells, 6, item.Requirement);                                   // Requirement
        }

        /// <summary>
        /// 设置单元格文本（支持换行）
        /// </summary>
        private void SetCellText(List<TableCell> cells, int index, string text)
        {
            if (index >= cells.Count) return;

            var cell = cells[index];
            var paragraphs = cell.Elements<Paragraph>().ToList();
            var para = paragraphs.FirstOrDefault() ?? new Paragraph();

            // 清空原有内容
            foreach (var run in para.Elements<Run>().ToList())
                run.Remove();

            if (!string.IsNullOrEmpty(text))
            {
                // 创建 RunProperties 设置 Arial 9pt
                var runProperties = new RunProperties
                {
                    RunFonts = new RunFonts
                    {
                        Ascii = "Arial",
                        HighAnsi = "Arial",
                        EastAsia = "Arial"
                    },
                    FontSize = new FontSize { Val = "16" }  // 9pt = 18 half-points
                };

                // 先把显式换行标记归一化为 CRLF，与 datasheet 侧 ReplaceBookmarkContent 保持同一套约定；
                // 否则同一段 testcondition 文本会在两个 docx 里一个换行、一个显示字面 "[/n]"。
                var normalized = TextReplaceHelper.NormalizeLineBreaks(text);

                // 👇 按换行符拆分（支持 \r\n、\n、\v）
                var lines = normalized.Split(new[] { "\r\n", "\n", "\v" }, StringSplitOptions.None);

                for (int i = 0; i < lines.Length; i++)
                {
                    // 每行创建独立的 Run，保证字体样式一致
                    var run = new Run((RunProperties)runProperties.CloneNode(true));
                    run.Append(new Text(lines[i])
                    {
                        Space = SpaceProcessingModeValues.Preserve  // 保留前后空格
                    });
                    para.Append(run);

                    // 如果不是最后一行，插入换行
                    if (i < lines.Length - 1)
                    {
                        var breakRun = new Run((RunProperties)runProperties.CloneNode(true));
                        breakRun.Append(new Break());
                        para.Append(breakRun);
                    }
                }
            }

            if (!cell.HasChildren)
                cell.Append(para);
        }

        /// <summary>
        /// 定位主数据表
        /// </summary>
        private Table? LocateMainTable(WordprocessingDocument doc)
        {
            // 优先通过书签定位
            var table = GetTableByBookmark(doc, "CheckListTable");
            if (table != null) return table;

            // 其次通过内容定位 (包含 "Index" 和 "Test Item" 等关键字)
            table = doc.MainDocumentPart?.Document.Body.Elements<Table>()
                .FirstOrDefault(t => t.InnerText.Contains("Index") && t.InnerText.Contains("Test Item"));
            if (table != null) return table;

            // 最后取第一个表格
            return doc.MainDocumentPart?.Document.Body.Elements<Table>().FirstOrDefault();
        }

        /// <summary>
        /// 通过书签定位表格
        /// </summary>
        private Table? GetTableByBookmark(WordprocessingDocument doc, string bookmarkName)
        {
            var bookmark = doc.MainDocumentPart?.Document.Body
                .Descendants<BookmarkStart>()
                .FirstOrDefault(b => b.Name == bookmarkName);

            return bookmark?.Ancestors<Table>().FirstOrDefault();
        }

        /// <summary>
        /// 处理洗后尺寸附表（DIM_001）：由区块首尾的标记书签界定范围，
        /// 删掉不用的那个区块，再向保留区块写入书签。
        ///
        /// 为什么用书签而不是「第 3 行标题文字」定位：模板空行数量、区块顺序、
        /// 区块是否位于文档末尾都会让文字定位失效，进而误删内容或抛出
        /// "The parent of this element is null."（两次删除区间重叠，遍历到已摘除元素）。
        /// 书签给出确定的起止索引，两个区间天然不相交。
        /// </summary>
        /// <param name="doc">checklist 文档。</param>
        /// <param name="appendix">
        /// 解析结果，提供保留/删除标记与书签字典；为 <c>null</c> 表示非 DIM_001，两块附表都要移除。
        /// </param>
        /// <exception cref="InvalidOperationException">
        /// 文档缺少 Body，或 4 个区块标记书签缺失 / 顺序错误 / 区间重叠时抛出。
        /// </exception>
        private void FillDimensionalStabilityAppendix(WordprocessingDocument doc, AppendixBookmarkResult? appendix)
        {
            var body = doc.MainDocumentPart?.Document.Body
                ?? throw new InvalidOperationException("Checklist 文档缺少 Body，无法处理洗后尺寸附表");

            // 必须取 Body 的直接子元素全量序列（Table 与 Paragraph 混排）：
            // 区块边界由「标记书签所在的段落」确定，而段落与表格在 Body 里是同级的
            var children = body.ChildElements.ToList();

            var fabricStart = IndexOfBookmarkNode(body, children, AppendixBookmarkResult.FabricBlockStart);
            var fabricEnd = IndexOfBookmarkNode(body, children, AppendixBookmarkResult.FabricBlockEnd);
            var garmentStart = IndexOfBookmarkNode(body, children, AppendixBookmarkResult.GarmentBlockStart);
            var garmentEnd = IndexOfBookmarkNode(body, children, AppendixBookmarkResult.GarmentBlockEnd);

            // 缺标记必须阻断：没有边界就无法安全删除，继续执行会误伤正文
            if (fabricStart < 0 || fabricEnd < 0 || garmentStart < 0 || garmentEnd < 0)
            {
                throw new InvalidOperationException(
                    "Checklist 模板缺少区块标记书签：需要 Annex_fabric_start / Annex_fabric_end / " +
                    "Annex_garment_start / Annex_garment_end。" +
                    $"实际得到 fabric={fabricStart}..{fabricEnd}，garment={garmentStart}..{garmentEnd}。");
            }

            if (fabricEnd < fabricStart || garmentEnd < garmentStart)
            {
                throw new InvalidOperationException(
                    $"区块标记书签顺序错误：fabric={fabricStart}..{fabricEnd}，garment={garmentStart}..{garmentEnd}，" +
                    "要求 end 必须位于 start 之后。");
            }

            // 区间重叠说明书签放错位置，此时任何删除都可能误伤，直接阻断
            if (fabricStart <= garmentEnd && garmentStart <= fabricEnd)
            {
                throw new InvalidOperationException(
                    $"两个区块的标记区间发生重叠：fabric={fabricStart}..{fabricEnd}，garment={garmentStart}..{garmentEnd}。" +
                    "请检查模板中 4 个标记书签的位置。");
            }

            // 删除任何内容之前先缓存两份节的页面设置副本：
            // 节 1（主表，横版）与节 2（Fabric，纵向）的 sectPr 分别挂在各自的分节符段落上。
            // 这些段落位于书签所代表的表格/段落之前，删除区块时不会被移除，
            // 但区块内容删掉后它们会变成「没有内容的节」，各自占一页空白——因此删除之后要重建分节结构。
            var mainSectPrHost = FindSectPrParagraphBefore(children, fabricStart);
            var fabricSectPrHost = FindSectPrParagraphBefore(children, garmentStart);

            var mainSectPrClone = (SectionProperties?)mainSectPrHost
                .ParagraphProperties?.SectionProperties?.CloneNode(true);
            var fabricSectPrClone = (SectionProperties?)fabricSectPrHost
                .ParagraphProperties?.SectionProperties?.CloneNode(true);

            // 非 DIM_001：模板中这两块洗后尺寸附表只服务 DIM_001，本次检测项不会用到，整块移除。
            // 两个区间各自由自己的书签界定、互不相交，因此不会出现「遍历到已摘除元素」的异常。
            if (appendix == null)
            {
                var removedGarment = RemoveRange(children, garmentStart, garmentEnd);
                var removedFabric = RemoveRange(children, fabricStart, fabricEnd);

                // 两块都删后只剩主表节：把主表节的页面设置搬到 Body，并剥离两个分节符段落的 sectPr，
                // 否则它们各自形成「空节」，各占一页空白。
                if (mainSectPrHost?.ParagraphProperties != null)
                {
                    mainSectPrHost.ParagraphProperties.RemoveAllChildren<SectionProperties>();
                }

                if (fabricSectPrHost?.ParagraphProperties != null)
                {
                    fabricSectPrHost.ParagraphProperties.RemoveAllChildren<SectionProperties>();
                }

                ReplaceBodySectPr(body, mainSectPrClone);

                var blankTrimmedForNonTarget = TrimTrailingBlank(body);
                var breakTrimmedForNonTarget = RemoveTrailingPageBreak(body);

                _logger.LogInformation(
                    "DIM_001 附表（非目标项）：移除 Fabric {Fabric} 个、Garment {Garment} 个元素，" +
                    "兜底清理尾部空白段落 {Blank} 个、分页符 {Break} 个",
                    removedFabric,
                    removedGarment,
                    blankTrimmedForNonTarget,
                    breakTrimmedForNonTarget);

                return;   // 没有书签要填
            }

            var isFabric = string.Equals(
                appendix.RetainMarker, AppendixBookmarkResult.FabricMarker, StringComparison.OrdinalIgnoreCase);

            var (deleteStart, deleteEnd) = isFabric ? (garmentStart, garmentEnd) : (fabricStart, fabricEnd);
            var (keepStart, keepEnd) = isFabric ? (fabricStart, fabricEnd) : (garmentStart, garmentEnd);

            // 先删不用的整个区块（区间已包含它自己的首尾标记段落）
            var removedElements = RemoveRange(children, deleteStart, deleteEnd);

            // 重建节结构，消除被删区块留下的「空节」空白页
            if (isFabric)
            {
                // 删的是 Garment：剩下主表 + Fabric 两节，Fabric 节应成为最后一节
                // → 剥离原 Fabric 分节符段落的 sectPr，把它的设置搬到 Body
                if (fabricSectPrHost?.ParagraphProperties != null)
                {
                    fabricSectPrHost.ParagraphProperties.RemoveAllChildren<SectionProperties>();
                }

                ReplaceBodySectPr(body, fabricSectPrClone);
            }
            else
            {
                // 删的是 Fabric：剩下主表 + Garment 两节，而 P_gs1 是两者之间唯一的分节符
                // → 保留段落本身，把它的 sectPr 换成主表节那份（横版），
                //   否则主表节会继承 Garment 的纵向设置
                ReplaceSectPrOf(fabricSectPrHost, mainSectPrClone);
            }

            // 再清掉保留区块的两个标记空段落——它们只是边界标记，产物里不该留下空行
            var removedMarkers = RemoveMarkerParagraphs(children, keepStart, keepEnd);

            _logger.LogInformation(
                "DIM_001 附表：保留 {Retain}，删除 {Remove} 区块（{Removed} 个元素）+ 清理标记段落 {Markers} 个",
                appendix.RetainMarker,
                appendix.RemoveMarker,
                removedElements,
                removedMarkers);

            BookmarkReplacer.Replace(doc.MainDocumentPart!, appendix.Values);

            // 分页符位置尚未确认（可能在区块内、也可能在独立的空段落里），保留尾部清理作兜底
            var blankTrimmed = TrimTrailingBlank(body);
            var breakTrimmed = RemoveTrailingPageBreak(body);

            if (blankTrimmed > 0 || breakTrimmed > 0)
            {
                _logger.LogInformation(
                    "DIM_001 附表：兜底清理尾部空白段落 {Blank} 个、分页符 {Break} 个",
                    blankTrimmed,
                    breakTrimmed);
            }
        }

        /// <summary>
        /// 找到书签所在位置对应的 Body 直接子元素索引。
        ///
        /// 书签必落在某个段落内；若被误放进表格单元格，则一路上溯到 Body 的直属子元素
        /// （此时粒度退化为该 Table），保证仍能返回有效索引而不是 -1。
        /// </summary>
        /// <param name="body">文档正文。</param>
        /// <param name="children">Body 直接子元素快照。</param>
        /// <param name="bookmarkName">书签名，忽略大小写比较。</param>
        /// <returns>索引；书签不存在或无法上溯到 Body 直属元素时返回 -1。</returns>
        private static int IndexOfBookmarkNode(
            Body body, List<OpenXmlElement> children, string bookmarkName)
        {
            var bookmark = body.Descendants<BookmarkStart>()
                .FirstOrDefault(b => string.Equals(
                    b.Name?.Value, bookmarkName, StringComparison.OrdinalIgnoreCase));

            if (bookmark == null) return -1;

            OpenXmlElement? node = bookmark;
            while (node != null && node.Parent != body)
            {
                node = node.Parent;
            }

            return node == null ? -1 : children.IndexOf(node);
        }

        /// <summary>
        /// 删除 children[start..endInclusive] 区间内的元素。
        ///
        /// 跳过 Body 级 <see cref="SectionProperties"/>（页面设置，删了文档损坏）；
        /// 跳过已被本次调用链更早删除摘掉的元素（<c>Parent</c> 为 null 时 <c>Remove()</c> 会抛异常）。
        /// </summary>
        /// <param name="children">Body 直接子元素快照。</param>
        /// <param name="start">起始索引（含）。</param>
        /// <param name="endInclusive">结束索引（含）。</param>
        /// <returns>实际移除的元素数量。</returns>
        private static int RemoveRange(List<OpenXmlElement> children, int start, int endInclusive)
        {
            if (start < 0 || endInclusive < start) return 0;

            var removed = 0;
            for (var i = start; i <= endInclusive && i < children.Count; i++)
            {
                if (children[i] is SectionProperties) continue;
                if (children[i].Parent == null) continue;

                children[i].Remove();
                removed++;
            }

            return removed;
        }

        /// <summary>
        /// 删除保留区块自己的两个标记空段落。
        ///
        /// 「不能删错」的三重保护：
        /// ① 索引越界 / 元素已被删除（<c>Parent</c> 为 null）→ 跳过；
        /// ② Body 级 <see cref="SectionProperties"/> → 跳过（页面设置不能删）；
        /// ③ 不是「空段落」→ 跳过。标记段落正常应为纯空段落；
        ///    若模板作者把书签放进了有内容的段落（如 Remark），宁可不删留两行空白，也不误删业务内容。
        /// </summary>
        /// <param name="children">Body 直接子元素快照。</param>
        /// <param name="indexA">保留区块起始标记的索引。</param>
        /// <param name="indexB">保留区块结束标记的索引。</param>
        /// <returns>实际移除的段落数量。</returns>
        private static int RemoveMarkerParagraphs(List<OpenXmlElement> children, int indexA, int indexB)
        {
            var removed = 0;

            // 从大到小删，避免中间状态干扰；两者相同（书签挤在同一段落）时只处理一次
            foreach (var i in new[] { indexA, indexB }.Distinct().OrderByDescending(x => x))
            {
                if (i < 0 || i >= children.Count) continue;
                if (children[i].Parent == null) continue;
                if (children[i] is SectionProperties) continue;

                if (children[i] is not Paragraph paragraph || !IsBlankParagraph(paragraph)) continue;

                paragraph.Remove();
                removed++;
            }

            return removed;
        }

        /// <summary>
        /// 从指定索引向前找第一个「携带段落级 sectPr 的 Body 直属段落」，即某个节的分节符段落。
        /// </summary>
        /// <param name="children">Body 直接子元素快照。</param>
        /// <param name="fromIndex">起始索引（不含），从此位置向前搜索。</param>
        /// <returns>命中的段落；找不到返回 null。</returns>
        private static Paragraph? FindSectPrParagraphBefore(List<OpenXmlElement> children, int fromIndex)
        {
            for (var i = Math.Min(fromIndex - 1, children.Count - 1); i >= 0; i--)
            {
                if (children[i] is Paragraph paragraph
                    && paragraph.ParagraphProperties?.SectionProperties != null)
                {
                    return paragraph;
                }
            }

            return null;
        }

        /// <summary>
        /// 用给定副本替换 Body 末尾的 sectPr（Word 要求 Body 必须有且仅有一个）。
        /// </summary>
        /// <param name="body">文档正文。</param>
        /// <param name="sectPrClone">要挂上的节属性副本；为 null 时不做任何事。</param>
        private static void ReplaceBodySectPr(Body body, SectionProperties? sectPrClone)
        {
            if (sectPrClone == null) return;

            var existing = body.Elements<SectionProperties>().LastOrDefault();
            if (existing != null) existing.Remove();

            // 副本可能仍挂在原段落上，先解绑再挂到 Body
            if (sectPrClone.Parent != null) sectPrClone.Remove();
            body.AppendChild(sectPrClone);
        }

        /// <summary>
        /// 把某个分节符段落 pPr 下的 sectPr 换成给定副本——段落本身保留，分节符不消失。
        /// </summary>
        /// <param name="sectPrParagraph">分节符段落。</param>
        /// <param name="sectPrClone">新的节属性副本。</param>
        private static void ReplaceSectPrOf(Paragraph? sectPrParagraph, SectionProperties? sectPrClone)
        {
            if (sectPrParagraph?.ParagraphProperties == null || sectPrClone == null) return;

            var existing = sectPrParagraph.ParagraphProperties.SectionProperties;
            if (existing != null)
            {
                if (sectPrClone.Parent != null) sectPrClone.Remove();
                existing.InsertAfterSelf(sectPrClone);
                existing.Remove();
            }
            else
            {
                if (sectPrClone.Parent != null) sectPrClone.Remove();
                sectPrParagraph.ParagraphProperties.AppendChild(sectPrClone);
            }
        }

        /// <summary>
        /// 从 Body 末尾向前清除空段落，避免删除区块后残留空白页。
        ///
        /// 遇到 Body 级 <see cref="SectionProperties"/> 跳过继续向前（它是页面设置，不能删）；
        /// 遇到有实际内容的元素立即停止，避免误删保留区块的内容。
        /// </summary>
        /// <param name="body">文档正文。</param>
        /// <returns>被移除的段落数量。</returns>
        private static int TrimTrailingBlank(Body body)
        {
            var removed = 0;
            var node = body.LastChild;

            while (node != null)
            {
                var previous = node.PreviousSibling();

                if (node is SectionProperties)
                {
                    node = previous;
                    continue;
                }

                if (node is Paragraph paragraph && IsBlankParagraph(paragraph))
                {
                    paragraph.Remove();
                    removed++;
                    node = previous;
                    continue;
                }

                break;
            }

            return removed;
        }

        /// <summary>
        /// 判断段落是否为「空段落」：没有文本内容，且不含图片、图表、域代码、
        /// 段落级分节符等实质元素。
        /// </summary>
        /// <param name="paragraph">待判断段落。</param>
        /// <returns>true 表示可安全删除。</returns>
        private static bool IsBlankParagraph(Paragraph paragraph)
        {
            if (!string.IsNullOrWhiteSpace(paragraph.InnerText)) return false;

            // 携带段落级 sectPr 的空段落是「分节符段落」：文字为空，但承载着该节的
            // 页面设置（纸张方向/尺寸、页边距、页眉页脚引用）。删掉它会连带丢失这些设置，
            // 实测表现为「删除附表后整份文档从横版变纵向」。
            if (paragraph.ParagraphProperties?.SectionProperties != null) return false;

            // 图片 / 图表 / 域代码（如页码域）都算实质内容，不能当空白删掉
            if (paragraph.Descendants<Drawing>().Any()) return false;
            if (paragraph.Descendants<FieldCode>().Any()) return false;

            return true;
        }

        /// <summary>
        /// 移除文档最后一个段落内的分页符。
        ///
        /// 模板中区块之间的分页符常写在「上一区块最后一段」内部，删除下一区块时不会被带走，
        /// 于是文档结尾多出一张空白页。这里只移除分页 Break，不动文字与其它格式。
        /// </summary>
        /// <param name="body">文档正文。</param>
        /// <returns>被移除的分页符数量。</returns>
        private static int RemoveTrailingPageBreak(Body body)
        {
            var lastParagraph = body.Elements<Paragraph>().LastOrDefault();
            if (lastParagraph == null) return 0;

            var pageBreaks = lastParagraph.Descendants<Break>()
                .Where(b => b.Type != null && b.Type.Value == BreakValues.Page)
                .ToList();

            foreach (var pageBreak in pageBreaks)
            {
                pageBreak.Remove();
            }

            return pageBreaks.Count;
        }

        /// <summary>
        /// 获取模板数据行 (包含表头结构的数据行)
        /// </summary>
        private TableRow? GetTemplateDataRow(Table table)
        {
            var rows = table.Elements<TableRow>().ToList();

            // 假设数据行是表头后的第一行 (索引1)
            if (rows.Count > 1)
                return rows[1];

            // 如果只有一行, 返回该行作为模板 (可能是单行模板)
            return rows.FirstOrDefault();
        }

        /// <summary>
        /// 获取克隆表中的对应数据行
        /// </summary>
        private TableRow? GetClonedDataRow(Table clonedTable, TableRow templateRow)
        {
            // 克隆表与原表结构一致, 取相同位置的行
            var rows = clonedTable.Elements<TableRow>().ToList();
            var originalRows = templateRow.Parent?.Elements<TableRow>().ToList();

            if (originalRows == null)
                return rows.ElementAtOrDefault(1); // 默认取第二行

            int index = originalRows.IndexOf(templateRow);
            if (index >= 0 && index < rows.Count)
                return rows[index];

            return rows.ElementAtOrDefault(1);
        }

        /// <summary>
        /// 更新组名 (可根据实际模板结构调整)
        /// </summary>
        private void UpdateGroupName(Table table, string groupName, int groupIndex)
        {
            // 尝试在表格中查找组名占位符并替换
            // 假设模板中有 "GroupName" 或 "Test Group" 字样
            foreach (var cell in table.Descendants<TableCell>())
            {
                var text = cell.InnerText;
                if (text.Contains("GroupName") || text.Contains("Test Group"))
                {
                    // 替换为实际组名
                    var paragraphs = cell.Elements<Paragraph>().ToList();
                    foreach (var para in paragraphs)
                    {
                        foreach (var run in para.Elements<Run>().ToList())
                            run.Remove();

                        para.Append(new Run(new Text($"Test Group: {groupName}")));
                    }
                    return;
                }
            }
        }

        /// <summary>
        /// 填充报告号
        /// </summary>
        /// <param name="doc"></param>
        /// <param name="reportNumber"></param>
        private void FillReportNumber(WordprocessingDocument doc, string reportNumber) 
        {
            // 优先通过书签定位
            var table = GetTableByBookmark(doc, "Test Report Number");

            // 其次通过内容定位 (包含 "Index" 和 "Test Item" 等关键字)
            table = doc.MainDocumentPart?.Document.Body.Elements<Table>()
                .FirstOrDefault(t => t.InnerText.Contains("Test Report Number"));

            var row = table.Elements<TableRow>().ElementAtOrDefault(ChecklistLayout.ReportNoRow);

            var cell = row.Elements<TableCell>().ElementAtOrDefault(ChecklistLayout.ReportNoCol);

            var cells = row.Elements<TableCell>().ToList();

            SetCellText(cells, ChecklistLayout.ReportNoCol, reportNumber);
        }

        /// <summary>
        /// 填充条形码到 Word 文档（仅通过行列坐标定位）
        /// </summary>
        private void FillBarcode(WordprocessingDocument doc, Bitmap barcode)
        {
            if (barcode == null) return;

            try
            {
                // 定位条形码表格
                var table = LocateTableByText(doc, ChecklistLayout.BarcodeTableMarker);
                if (table == null) return;

                // 获取指定行
                var row = table.Elements<TableRow>().ElementAtOrDefault(ChecklistLayout.BarcodeRow);
                if (row == null) return;

                // 获取指定列
                var cell = row.Elements<TableCell>().ElementAtOrDefault(ChecklistLayout.BarcodeCol);
                if (cell == null) return;

                // 插入条形码
                InsertBarcodeIntoCell(cell, doc, barcode);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"填充条形码失败: {ex.Message}");
            }
        }

        /// <summary>
        /// 通过书签定位表格
        /// </summary>
        private Table? LocateTableByText(WordprocessingDocument doc, string bookmarkName)
        {
            // 优先通过书签定位
            var table = GetTableByBookmark(doc, "Barcode");
            if (table != null) return table;

            // 其次通过内容定位 (包含 "Index" 和 "Test Item" 等关键字)
            table = doc.MainDocumentPart?.Document.Body.Elements<Table>()
                .FirstOrDefault(t => t.InnerText.Contains("BarCode"));
            if (table != null) return table;

            // 最后取第一个表格
            return doc.MainDocumentPart?.Document.Body.Elements<Table>().FirstOrDefault();
        }

        /// <summary>
        /// 在单元格中插入条形码
        /// </summary>
        private void InsertBarcodeIntoCell(TableCell cell, WordprocessingDocument doc, Bitmap barcode)
        {
            // 获取或创建段落
            var para = cell.Elements<Paragraph>().FirstOrDefault() ?? new Paragraph();

            // 清空段落内容
            para.RemoveAllChildren<Run>();

            // 创建条形码 Drawing
            var drawing = CreateBarcodeDrawing(doc, barcode);
            if (drawing != null)
            {
                var run = new Run();
                run.Append(drawing);
                para.Append(run);
            }

            // 如果单元格没有段落，添加段落
            if (!cell.HasChildren)
            {
                cell.Append(para);
            }
        }

        /// <summary>
        /// Checklist 模板坐标常量
        /// </summary>
        private static class ChecklistLayout
        {
            // ==================== 表定位标记 ====================
            public const string MainTableMarker = "CheckListTable";      // 主数据表书签
            public const string BarcodeTableMarker = "Barcode";     // 条形码所在表书签

            // ==================== 条形码坐标 ====================
            public const int BarcodeRow = 4;         // 条形码所在行 (0-based)
            public const int BarcodeCol = 4;         // 条形码所在列 (0-based)

            public const int ReportNoRow = 0;         // 报告号所在行 (0-based)
            public const int ReportNoCol = 1;         // 报告号所在列 (0-based)
        }



        /// <summary>
        /// 创建条形码 Drawing 对象（兼容旧版本 OpenXml）
        /// </summary>
        private Drawing? CreateBarcodeDrawing(WordprocessingDocument doc, Bitmap barcode)
        {
            try
            {
                using var memoryStream = new MemoryStream();
                barcode.Save(memoryStream, ImageFormat.Png);
                var imageBytes = memoryStream.ToArray();

                var imagePart = doc.MainDocumentPart?.AddImagePart(ImagePartType.Png);
                if (imagePart == null) return null;

                using var imageStream = new MemoryStream(imageBytes);
                imagePart.FeedData(imageStream);

                var imageId = GetNextImageId(doc);
                var emuWidth = (long)(barcode.Width * 9525);
                var emuHeight = (long)(barcode.Height * 9525);
                var relationshipId = doc.MainDocumentPart?.GetIdOfPart(imagePart) ?? "";

                // 使用 DocumentFormat.OpenXml.Wordprocessing.Inline（旧版本）
                var element = new Drawing(
                    new DocumentFormat.OpenXml.Drawing.Wordprocessing.Inline(
                        new DocumentFormat.OpenXml.Drawing.Wordprocessing.Extent { Cx = emuWidth, Cy = emuHeight },
                       new DocumentFormat.OpenXml.Drawing.Wordprocessing.EffectExtent { LeftEdge = 0L, TopEdge = 0L, RightEdge = 0L, BottomEdge = 0L },
                        new DocumentFormat.OpenXml.Drawing.Wordprocessing.DocProperties { Id = (uint)imageId, Name = "Barcode" },
                        new DocumentFormat.OpenXml.Drawing.NonVisualGraphicFrameDrawingProperties(
                            new DocumentFormat.OpenXml.Drawing.GraphicFrameLocks { NoChangeAspect = true }
                        ),
                        new DocumentFormat.OpenXml.Drawing.Graphic(
                            new DocumentFormat.OpenXml.Drawing.GraphicData(
                                new DocumentFormat.OpenXml.Drawing.Pictures.Picture(
                                    new DocumentFormat.OpenXml.Drawing.Pictures.NonVisualPictureProperties(
                                        new DocumentFormat.OpenXml.Drawing.Pictures.NonVisualDrawingProperties { Id = (uint)imageId, Name = "Barcode" },
                                        new DocumentFormat.OpenXml.Drawing.Pictures.NonVisualPictureDrawingProperties()
                                    ),
                                    new DocumentFormat.OpenXml.Drawing.Pictures.BlipFill(
                                        new DocumentFormat.OpenXml.Drawing.Blip(
                                            new DocumentFormat.OpenXml.Drawing.BlipExtensionList(
                                                new DocumentFormat.OpenXml.Drawing.BlipExtension { Uri = "{28A0092B-C50C-407E-A947-70E740481C1C}" }
                                            )
                                        )
                                        {
                                            Embed = relationshipId,
                                            CompressionState = DocumentFormat.OpenXml.Drawing.BlipCompressionValues.Print
                                        },
                                        new DocumentFormat.OpenXml.Drawing.Stretch(new DocumentFormat.OpenXml.Drawing.FillRectangle())
                                    ),
                                    new DocumentFormat.OpenXml.Drawing.Pictures.ShapeProperties(
                                        new DocumentFormat.OpenXml.Drawing.Transform2D(
                                            new DocumentFormat.OpenXml.Drawing.Offset { X = 0L, Y = 0L },
                                            new DocumentFormat.OpenXml.Drawing.Extents { Cx = emuWidth, Cy = emuHeight }
                                        ),
                                        new DocumentFormat.OpenXml.Drawing.PresetGeometry(new DocumentFormat.OpenXml.Drawing.AdjustValueList())
                                        {
                                            Preset = DocumentFormat.OpenXml.Drawing.ShapeTypeValues.Rectangle
                                        }
                                    )
                                )
                            )
                            { Uri = "http://schemas.openxmlformats.org/drawingml/2006/picture" }
                        )
                    )
                    {
                        DistanceFromTop = 0U,
                        DistanceFromBottom = 0U,
                        DistanceFromLeft = 0U,
                        DistanceFromRight = 0U
                    }
                );

                return element;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"创建条形码失败: {ex.Message}");
                return null;
            }
        }


        /// <summary>
        /// 获取下一个可用的图片 ID
        /// </summary>
        private int GetNextImageId(WordprocessingDocument doc)
        {
            var maxId = 0;
            var drawings = doc.MainDocumentPart?.Document.Body
                .Descendants<DocumentFormat.OpenXml.Wordprocessing.Drawing>().ToList();

            if (drawings != null)
            {
                foreach (var drawing in drawings)
                {
                    var docProps = drawing.Descendants<DocumentFormat.OpenXml.Drawing.Wordprocessing.DocProperties>().FirstOrDefault();
                    if (docProps?.Id?.Value != null)
                    {
                        int id = (int)docProps.Id.Value;
                        if (id > maxId)
                            maxId = id;
                    }
                }
            }

            return maxId + 1;
        }

    }
}
