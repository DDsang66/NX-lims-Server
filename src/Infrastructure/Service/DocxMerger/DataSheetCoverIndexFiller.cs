using System.Globalization;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using NX_lims_Softlines_Command_System.src.Domain.Share.DependencyInject;
using NX_lims_Softlines_Command_System.src.Infrastructure.Interface;

namespace NX_lims_Softlines_Command_System.src.Infrastructure.Service.DocxMerger
{
    /// <summary>
    /// 填写 DataSheet_Cover 的封面单号/日期，并按子文档动态生成 Index 目录。
    ///
    /// 模板约定（DataSheet_Cover.docx）：
    /// - 封面表：行内含 ReportNumber / Date 标签，右侧相邻单元格为值；
    /// - 目录表：首行 Index:，其后是跨两列空白行，再往下为「序号 | 名称」两列目录行。
    /// </summary>
    public class DataSheetCoverIndexFiller : IDataSheetCoverIndexFiller, IScopedDependency
    {
        public void Fill(
            string mergedDocxPath,
            string reportNumber,
            DateTime date,
            IReadOnlyList<string> sourceDocxPaths)
        {
            if (string.IsNullOrWhiteSpace(mergedDocxPath))
                throw new ArgumentException("合并文件路径不能为空", nameof(mergedDocxPath));

            var titles = (sourceDocxPaths ?? Array.Empty<string>())
                .Select(ReadDatasheetTitle)
                .ToList();

            using var doc = WordprocessingDocument.Open(mergedDocxPath, true);
            var body = doc.MainDocumentPart?.Document?.Body
                ?? throw new InvalidOperationException("合并文档缺少正文（Body）");

            var tables = body.Descendants<Table>().ToList();

            FillCover(tables, reportNumber, date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            FillIndex(tables, titles);

            doc.MainDocumentPart!.Document.Save();
        }

        private static void FillCover(List<Table> tables, string reportNumber, string dateText)
        {
            foreach (var table in tables)
            {
                var filledReport = false;
                var filledDate = false;

                foreach (var row in table.Elements<TableRow>())
                {
                    var cells = row.Elements<TableCell>().ToList();

                    for (var i = 0; i < cells.Count - 1; i++)
                    {
                        var label = NormalizeLabel(GetCellText(cells[i]));

                        if (!filledReport && label == "reportnumber")
                        {
                            SetCellText(cells[i + 1], reportNumber);
                            filledReport = true;
                        }
                        else if (!filledDate && label == "date")
                        {
                            SetCellText(cells[i + 1], dateText);
                            filledDate = true;
                        }
                    }
                }

                if (filledReport || filledDate)
                    return;
            }
        }

        private static void FillIndex(List<Table> tables, IReadOnlyList<string> titles)
        {
            foreach (var table in tables)
            {
                var rows = table.Elements<TableRow>().ToList();
                var headerRowIndex = -1;

                for (var i = 0; i < rows.Count; i++)
                {
                    var rowText = NormalizeLabel(GetRowText(rows[i]));
                    if (rowText == "index" || rowText.StartsWith("index"))
                    {
                        headerRowIndex = i;
                        break;
                    }
                }

                if (headerRowIndex < 0) continue;

                // 目录数据行：头部之后、含两个单元格的行（跳过跨两列的空白分隔行）
                var entryRows = new List<TableRow>();
                for (var i = headerRowIndex + 1; i < rows.Count; i++)
                {
                    if (rows[i].Elements<TableCell>().Count() >= 2)
                        entryRows.Add(rows[i]);
                }

                if (entryRows.Count == 0)
                    throw new InvalidOperationException("DataSheet_Cover 目录表缺少目录数据行");

                // 条目超过模板预留行数时，克隆最后一个目录行补足
                var templateRow = entryRows[^1];
                while (entryRows.Count < titles.Count)
                {
                    var cloned = (TableRow)templateRow.CloneNode(true);
                    templateRow.InsertAfterSelf(cloned);
                    entryRows.Add(cloned);
                    templateRow = cloned;
                }

                for (var i = 0; i < entryRows.Count; i++)
                {
                    var cells = entryRows[i].Elements<TableCell>().ToList();
                    if (cells.Count < 2) continue;

                    if (i < titles.Count)
                    {
                        SetCellText(cells[0], (i + 1).ToString(CultureInfo.InvariantCulture));
                        SetCellText(cells[1], titles[i]);
                    }
                    else
                    {
                        // 多余预留行保持空白
                        SetCellText(cells[0], string.Empty);
                        SetCellText(cells[1], string.Empty);
                    }
                }

                return;
            }

            throw new InvalidOperationException("未在底稿中找到 Index 目录表");
        }

        /// <summary>
        /// 读取 datasheet docx 中的首个标题（跳过 Test Report Number / Test Method 等表头行）。
        /// 提取不到时退回文件名。
        /// </summary>
        private static string ReadDatasheetTitle(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                return Path.GetFileNameWithoutExtension(path);

            using var doc = WordprocessingDocument.Open(path, false);
            var body = doc.MainDocumentPart?.Document?.Body;

            if (body != null)
            {
                foreach (var table in body.Descendants<Table>())
                {
                    foreach (var row in table.Elements<TableRow>())
                    {
                        var text = NormalizeWhitespace(GetRowText(row));
                        if (string.IsNullOrEmpty(text)) continue;

                        var normalized = NormalizeLabel(text);
                        if (normalized.Contains("testreportnumber", StringComparison.Ordinal)) continue;
                        if (normalized.Contains("testmethod", StringComparison.Ordinal)) continue;

                        return text;
                    }
                }
            }

            return Path.GetFileNameWithoutExtension(path);
        }

        /* ============================================================
         * OpenXML / 文本工具
         * ============================================================ */

        private static void SetCellText(TableCell? cell, string? text)
        {
            if (cell == null) return;

            var refRun = cell.Descendants<Run>().FirstOrDefault(r => r.RunProperties != null)
                         ?? cell.Descendants<Run>().FirstOrDefault();

            RunProperties runProps;
            if (refRun?.RunProperties != null)
            {
                runProps = (RunProperties)refRun.RunProperties.CloneNode(true);
            }
            else
            {
                runProps = new RunProperties();
                var markProps = cell.Elements<Paragraph>().FirstOrDefault()
                    ?.ParagraphProperties?.GetFirstChild<ParagraphMarkRunProperties>();
                if (markProps != null)
                {
                    foreach (var child in markProps.ChildElements)
                        runProps.Append(child.CloneNode(true));
                }
            }

            var paragraphs = cell.Elements<Paragraph>().ToList();
            for (var i = 1; i < paragraphs.Count; i++) paragraphs[i].Remove();

            var paragraph = paragraphs.FirstOrDefault();
            if (paragraph == null)
            {
                paragraph = new Paragraph();
                cell.Append(paragraph);
            }

            foreach (var run in paragraph.Elements<Run>().ToList())
                run.Remove();

            if (string.IsNullOrEmpty(text)) return;

            var newRun = new Run(runProps);
            newRun.Append(new Text(text) { Space = SpaceProcessingModeValues.Preserve });
            paragraph.Append(newRun);
        }

        private static string GetCellText(TableCell? cell)
        {
            if (cell == null) return string.Empty;
            return string.Concat(cell.Descendants<Text>().Select(t => t.Text));
        }

        private static string GetRowText(TableRow row)
            => string.Concat(row.Elements<TableCell>().Select(GetCellText));

        private static string NormalizeWhitespace(string? text)
        {
            if (string.IsNullOrWhiteSpace(text)) return string.Empty;
            return string.Join(" ", text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).Trim();
        }

        private static string NormalizeLabel(string? text)
        {
            if (string.IsNullOrEmpty(text)) return string.Empty;

            return new string(text
                .Where(c => !char.IsWhiteSpace(c) && c != ':' && c != '：')
                .ToArray())
                .ToLowerInvariant();
        }
    }
}
