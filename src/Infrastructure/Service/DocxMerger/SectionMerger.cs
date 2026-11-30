using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using NX_lims_Softlines_Command_System.src.Domain.Contract.Util;

namespace NX_lims_Softlines_Command_System.src.Infrastructure.Service.DocxMerger
{
    internal static class SectionMerger
    {
        /// <summary>
        /// 把单个子文档作为新的一节追加到目标文档末尾。
        /// </summary>
        /// <param name="targetDoc">目标文档（已打开为可写）。</param>
        /// <param name="section">
        /// 子文档契约。除路径外还可携带 per-section 选项（如 <see cref="DocxMergeSection.CopyHeaderFooter"/>）；
        /// 合并层只按值执行，不做任何业务判断。
        /// </param>
        /// <param name="options">全局合并选项。</param>
        /// <param name="logger">日志。</param>
        /// <exception cref="ArgumentNullException">section 为 null。</exception>
        /// <exception cref="InvalidOperationException">目标或源文档缺少 MainDocumentPart / Body。</exception>
        public static void Append(
            WordprocessingDocument targetDoc,
            DocxMergeSection section,
            DocxMergeOptions options,
            ILogger logger)
        {
            if (section == null) throw new ArgumentNullException(nameof(section));

            var sourcePath = section.FilePath;

            // 三态解析：per-section 覆盖优先，null 时回落全局设置。
            // true = 继承前一节（页眉页脚 + 同页继续）；false = 各自带页眉 + 另起一页。
            var inheritPreviousSection = section.InheritPreviousSection ?? options.InheritPreviousSection;

            var targetMain = targetDoc.MainDocumentPart
                             ?? throw new InvalidOperationException("目标文档缺少 MainDocumentPart");
            var targetBody = targetMain.Document.Body
                             ?? throw new InvalidOperationException("目标文档缺少 Body");

            using var sourceDoc = WordprocessingDocument.Open(sourcePath, false);
            var sourceMain = sourceDoc.MainDocumentPart;
            if (sourceMain == null)
            {
                logger.LogWarning("子文档 {File} 无 MainDocumentPart，跳过", sourcePath);
                return;
            }

            var sourceBody = sourceMain.Document.Body
                             ?? throw new InvalidOperationException("子文档缺少 Body");

            // ★ 只取一次，缓存
            var sourceSectPr = sourceBody.Descendants<SectionProperties>().FirstOrDefault();

            // 1. 移动目标末尾 sectPr
            MoveTrailingSectionPropertiesIntoLastParagraph(targetBody);

            // 1.5 继承前一节时使用 Continuous 分节符，两节内容会紧贴在一起；
            //     插入一个空段落做视觉分隔，避免上一份的末行与本份首行黏连。
            //     空段落属于新节的起始，不影响前一节的排版。
            if (inheritPreviousSection)
            {
                targetBody.AppendChild(new Paragraph());
            }

            // 1.6 继承模式下，本份文档自带的报告号表头会与前一节重复，删掉第一个表格的前 N 行。
            //     注意：改的是 OpenXML 内存 DOM，源文档以只读方式打开且不调用 Save，磁盘文件不受影响；
            //     后续的 sourceChildren 与克隆循环会自动带上「已删行」的表格。
            if (inheritPreviousSection && options.TrimLeadingTableRows > 0)
            {
                RemoveLeadingTableRows(sourceBody, options.TrimLeadingTableRows, logger);
            }

            // 2. 计算有效内容末尾
            var sourceChildren = sourceBody.ChildElements.ToList();
            int lastValidIndex = ComputeLastValidIndex(sourceChildren);

            // 3. 追加内容
            for (int i = 0; i <= lastValidIndex; i++)
            {
                var element = sourceChildren[i];
                if (element is SectionProperties) continue;

                if (element is Paragraph p && p.ParagraphProperties?.SectionProperties != null)
                {
                    var newPara = (Paragraph)p.CloneNode(true);
                    newPara.ParagraphProperties!.RemoveAllChildren<SectionProperties>();
                    targetBody.AppendChild(newPara);
                    continue;
                }

                targetBody.AppendChild(element.CloneNode(true));
            }

            // 4. 创建新节（★ 传入缓存的 sourceSectPr）
            var newSectPr = BuildSectionProperties(sourceSectPr, options, inheritPreviousSection);

            // 5. 复制页眉页脚：继承模式**不写** headerReference，
            //    Word 因此按分节规则继承前一节的页眉页脚。
            if (!inheritPreviousSection)
            {
                RelationshipCopier.CopyHeaderFooterReferences(
                    sourceMain, targetMain, sourceSectPr, newSectPr, logger);
            }

            logger.LogDebug(
                "追加 {File}：InheritPreviousSection={Inherit}，SectionType={Type}",
                sourcePath,
                inheritPreviousSection,
                inheritPreviousSection ? "Continuous" : "NextPage/Default");

            targetBody.AppendChild(newSectPr);
        }

        private static void MoveTrailingSectionPropertiesIntoLastParagraph(Body targetBody)
        {
            var currentSectPr = targetBody.Elements<SectionProperties>().LastOrDefault();
            if (currentSectPr == null) return;

            currentSectPr.Remove();

            var lastPara = targetBody.Elements<Paragraph>().LastOrDefault();
            if (lastPara != null)
            {
                lastPara.ParagraphProperties ??= new ParagraphProperties();
                lastPara.ParagraphProperties.SectionProperties = currentSectPr;
            }
            else
            {
                var p = new Paragraph
                {
                    ParagraphProperties = new ParagraphProperties
                    {
                        SectionProperties = currentSectPr
                    }
                };
                targetBody.AppendChild(p);
            }
        }

        private static int ComputeLastValidIndex(IList<DocumentFormat.OpenXml.OpenXmlElement> children)
        {
            int lastValidIndex = children.Count - 1;
            for (int i = children.Count - 1; i >= 0; i--)
            {
                var el = children[i];
                if (el is SectionProperties) continue;

                if (el is Paragraph p)
                {
                    var text = p.InnerText?.Trim() ?? "";
                    if (string.IsNullOrEmpty(text))
                    {
                        lastValidIndex = i - 1;
                        continue;
                    }
                }
                break;
            }
            return lastValidIndex;
        }

        /// <summary>
        /// 删除源文档正文第一个表格的前若干行（用于去掉与前一节重复的报告号表头）。
        ///
        /// 只处理 **Body 直接子元素**里的第一个 <see cref="Table"/>，刻意不用 <c>Descendants</c>：
        /// 后者会把嵌套在 TableCell 内的表格也算进来，容易删错对象。
        ///
        /// 异常情况一律不阻断合并，仅记录日志：
        /// · 正文没有表格 → WARN，跳过；
        /// · 表格行数不足 → WARN，删除实际存在的行（有多少删多少）。
        /// </summary>
        /// <param name="sourceBody">源文档正文（内存 DOM，改动不落盘）。</param>
        /// <param name="rowCount">要删除的行数。</param>
        /// <param name="logger">日志。</param>
        private static void RemoveLeadingTableRows(Body sourceBody, int rowCount, ILogger logger)
        {
            var firstTable = sourceBody.Elements<Table>().FirstOrDefault();
            if (firstTable == null)
            {
                logger.LogWarning(
                    "子文档正文没有表格，跳过删除报告号表头（TrimLeadingTableRows={RowCount}）",
                    rowCount);
                return;
            }

            // 先取全量再删：Remove 之后集合会变，日志里需要的是删除前的行数
            var allRows = firstTable.Elements<TableRow>().ToList();

            if (allRows.Count < rowCount)
            {
                logger.LogWarning(
                    "第一个表格只有 {Actual} 行，不足 {Expect} 行，将删除实际存在的行",
                    allRows.Count,
                    rowCount);
            }

            foreach (var row in allRows.Take(rowCount))
            {
                row.Remove();
            }
        }

        /// <summary>
        /// 为新节构造 <see cref="SectionProperties"/>。
        ///
        /// 分节符决策（两个分支都完全确定，不依赖源文档的偶然状态）：
        /// · 继承前一节 → Continuous（同页继续），**覆盖**源文档可能存在的 nextPage；
        /// · 非继承 → 按 <see cref="DocxMergeOptions.DefaultSectionBreak"/> 强制分节。
        ///   这里刻意不再克隆源文档的 SectionType：Word 保存的 docx 通常显式带 nextPage，
        ///   跟随它会让全局配置形同虚设。
        ///
        /// PageSize / PageMargin 始终克隆源文档自身的设置，与继承模式无关。
        /// </summary>
        /// <param name="sourceSectPr">源文档的节属性，可为 null。</param>
        /// <param name="options">全局合并选项（提供非继承模式下的分节符类型）。</param>
        /// <param name="inheritPreviousSection">是否继承前一节；true 时强制 Continuous。</param>
        /// <returns>构造好的新节属性。</returns>
        private static SectionProperties BuildSectionProperties(
            SectionProperties? sourceSectPr,
            DocxMergeOptions options,
            bool inheritPreviousSection)
        {
            var newSectPr = new SectionProperties();

            // 1. 分节符类型：继承模式固定 Continuous，否则按全局配置
            newSectPr.AppendChild(new SectionType
            {
                Val = inheritPreviousSection
                    ? SectionMarkValues.Continuous
                    : MapSectionMark(options.DefaultSectionBreak)
            });

            // 2. 页面尺寸与页边距：始终跟随源文档（本项不受继承开关影响）
            if (sourceSectPr != null)
            {
                var pgSz = sourceSectPr.Elements<PageSize>().FirstOrDefault();
                if (pgSz != null) newSectPr.AppendChild(pgSz.CloneNode(true));

                var pgMar = sourceSectPr.Elements<PageMargin>().FirstOrDefault();
                if (pgMar != null) newSectPr.AppendChild(pgMar.CloneNode(true));
            }

            return newSectPr;
        }

        private static SectionMarkValues MapSectionMark(SectionBreakType type) => type switch
        {
            SectionBreakType.NextPage => SectionMarkValues.NextPage,
            SectionBreakType.Continuous => SectionMarkValues.Continuous,
            SectionBreakType.EvenPage => SectionMarkValues.EvenPage,
            SectionBreakType.OddPage => SectionMarkValues.OddPage,
            _ => SectionMarkValues.NextPage
        };
    }
}
