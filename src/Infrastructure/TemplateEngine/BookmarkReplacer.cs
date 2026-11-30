using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;

namespace NX_lims_Softlines_Command_System.src.Infrastructure.TemplateEngine
{
    /// <summary>
    /// Word 书签替换的公共实现。
    ///
    /// 从 <c>DataSheetFillingEngine</c> 抽出，供 datasheet 与 checklist 两条链路共用：
    /// 前者按数据模型替换整份文书，后者只在部分场景（如 DIM_001 洗后尺寸附表）替换若干书签。
    /// 抽出的理由是两者需要的替换语义完全相同，各写一份会产生第二套 `[/n]` 解码与 Run 复用规则。
    /// </summary>
    public static class BookmarkReplacer
    {
        /// <summary>
        /// 替换文档中的所有书签。
        ///
        /// 只处理字典里存在同名键的书签，未出现在字典中的书签保持原样。
        /// </summary>
        /// <param name="mainPart">主文档部件。</param>
        /// <param name="values">书签名 → 目标文本；书签名比较由调用方决定（此处按字典自身比较器匹配）。</param>
        public static void Replace(MainDocumentPart mainPart, IReadOnlyDictionary<string, string> values)
        {
            if (mainPart == null) throw new ArgumentNullException(nameof(mainPart));
            if (values == null) throw new ArgumentNullException(nameof(values));

            var body = mainPart.Document.Body;
            if (body == null) return;

            var bookmarks = body.Descendants<BookmarkStart>()
                .Where(b => b.Name != null && values.ContainsKey(b.Name!))
                .ToList();

            foreach (var bookmark in bookmarks)
            {
                var bookmarkEnd = body.Descendants<BookmarkEnd>()
                    .FirstOrDefault(e => e.Id == bookmark.Id);

                if (bookmarkEnd == null) continue;

                var paragraph = bookmark.Ancestors<Paragraph>().FirstOrDefault();
                if (paragraph == null) continue;

                var runsBetween = paragraph.Elements<Run>()
                    .SkipWhile(r => !r.Elements<BookmarkStart>().Any(b => b.Id == bookmark.Id))
                    .TakeWhile(r => !r.Elements<BookmarkEnd>().Any(e => e.Id == bookmarkEnd.Id))
                    .ToList();

                var targetValue = values[bookmark.Name!];
                ReplaceContent(bookmark, runsBetween, targetValue);
            }
        }

        /// <summary>
        /// 替换单个书签的内容。
        ///
        /// 换行处理：值中的 <see cref="TextReplaceHelper.LineBreakMarker"/>（<c>[/n]</c>）会被转成
        /// &lt;w:br/&gt;。必须用 Break 而不是直接写 \r\n —— &lt;w:t&gt; 内部的换行会被 Word 忽略，
        /// 这也是此前 datasheet 侧无法多行、而 checklist 侧（<c>SetCellText</c> 手写 Break）可以的原因。
        /// </summary>
        /// <param name="bookmark">书签起点。</param>
        /// <param name="runsBetween">书签范围内的 Run 集合。</param>
        /// <param name="targetValue">要写入的文本，可含换行标记 <c>[/n]</c>。</param>
        private static void ReplaceContent(BookmarkStart bookmark, List<Run> runsBetween, string targetValue)
        {
            Run run;

            if (runsBetween.Any())
            {
                // 保留第一个 Run（连同它的 RunProperties → 样式不变），移除范围内多余的 Run
                run = runsBetween.First();
                foreach (var extra in runsBetween.Skip(1))
                {
                    extra.Remove();
                }
            }
            else
            {
                // 若书签内无内容，在 BookmarkStart 后插入新 Run
                run = new Run();
                bookmark.Parent!.InsertAfter(run, bookmark);
            }

            // 清空原内容后按行重建。Text 与 Break 可以在同一个 Run 内交替出现，
            // 单 Run 方案让所有行天然共享同一套 RunProperties，不必逐行克隆样式。
            run.RemoveAllChildren<Text>();
            run.RemoveAllChildren<Break>();

            var lines = (targetValue ?? string.Empty)
                .Split(TextReplaceHelper.LineBreakMarker, StringSplitOptions.None);

            for (var i = 0; i < lines.Length; i++)
            {
                if (i > 0) run.Append(new Break());
                run.Append(new Text(lines[i]) { Space = SpaceProcessingModeValues.Preserve });
            }
        }
    }
}
