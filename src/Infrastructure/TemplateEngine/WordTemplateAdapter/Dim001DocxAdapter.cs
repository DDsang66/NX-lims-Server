using System.Globalization;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using NX_lims_Softlines_Command_System.src.Application.Interface;
using NX_lims_Softlines_Command_System.src.Domain.Contract.Util;
using NX_lims_Softlines_Command_System.src.Domain.Share.DependencyInject;

namespace NX_lims_Softlines_Command_System.src.Infrastructure.TemplateEngine.WordTemplateAdapter
{
    /// <summary>
    /// DIM_001 数据单 docx 读写适配器（OpenXML）。
    /// 只负责定位表格/单元格/书签与读写文本，业务公式由 Domain 的 Dim001CalculationDomainService 负责。
    ///
    /// 模板约定（Fabric / Mango 等变体）：
    /// - 明细表：表头行含 Original / After(Wash) / Shrinkage / Average，可横向并排多个 Sample 块；
    /// - 数据行：行首标签以 Warp / Weft 开头；
    /// - 汇总表：含 Sample_result_n 书签（样本名），下方有 Lengthwise(经向) / Widthwise(纬向) 两行。
    /// </summary>
    public class Dim001DocxAdapter : IDim001DocxAdapter, IScopedDependency
    {
        public IReadOnlyList<Dim001SampleInput> ReadInputs(string filePath, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();

            using var doc = WordprocessingDocument.Open(filePath, false);
            var body = doc.MainDocumentPart?.Document?.Body
                ?? throw new InvalidOperationException("DIM_001 文档缺少正文（Body）");

            var blocks = LocateDataBlocks(body);
            if (blocks.Count == 0)
                throw new InvalidOperationException("DIM_001 模板中未找到包含 Original / After Wash 的数据表");

            var inputs = new List<Dim001SampleInput>(blocks.Count);

            foreach (var block in blocks)
            {
                ct.ThrowIfCancellationRequested();

                var warpRows = block.WarpRows
                    .Select(r => ReadRowInput(r, block))
                    .ToList();
                var weftRows = block.WeftRows
                    .Select(r => ReadRowInput(r, block))
                    .ToList();

                inputs.Add(new Dim001SampleInput(
                    block.SampleIndex,
                    block.SampleName,
                    warpRows,
                    weftRows));
            }

            return inputs;
        }

        public void WriteResults(string filePath, IReadOnlyList<Dim001SampleResult> results, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();

            using var doc = WordprocessingDocument.Open(filePath, true);
            var mainPart = doc.MainDocumentPart;
            var body = mainPart?.Document?.Body
                ?? throw new InvalidOperationException("DIM_001 文档缺少正文（Body）");

            var blocks = LocateDataBlocks(body);
            var blockByIndex = blocks.ToDictionary(b => b.SampleIndex);
            var resultByIndex = results.ToDictionary(r => r.SampleIndex);

            // 1. 明细表：逐行 Shrinkage + Warp/Weft 的 Average
            foreach (var (sampleIndex, result) in resultByIndex)
            {
                ct.ThrowIfCancellationRequested();
                if (!blockByIndex.TryGetValue(sampleIndex, out var block)) continue;

                var rowResults = result.WarpRows
                    .Concat(result.WeftRows)
                    .ToDictionary(r => r.RowLabel, StringComparer.OrdinalIgnoreCase);

                foreach (var rowRef in block.WarpRows.Concat(block.WeftRows))
                {
                    if (!rowResults.TryGetValue(rowRef.Label, out var rowResult)) continue;

                    var shrinkageCell = GetCellAtGridCol(rowRef.Row, block.ShrinkageCol);
                    SetCellText(shrinkageCell, rowResult.ShrinkageText ?? string.Empty);
                }

                if (block.AverageCol.HasValue)
                {
                    var firstWarpRow = block.WarpRows.FirstOrDefault();
                    if (firstWarpRow != null)
                    {
                        var cell = GetCellAtGridCol(firstWarpRow.Row, block.AverageCol.Value);
                        SetCellText(cell, result.WarpAverageText ?? string.Empty);
                    }

                    var firstWeftRow = block.WeftRows.FirstOrDefault();
                    if (firstWeftRow != null)
                    {
                        var cell = GetCellAtGridCol(firstWeftRow.Row, block.AverageCol.Value);
                        SetCellText(cell, result.WeftAverageText ?? string.Empty);
                    }
                }
            }

            // 2. 汇总表：Sample_result_n 填样本名；经向/纬向行按列填 Average
            var summary = LocateSummary(body);
            if (summary != null)
            {
                var sampleNames = resultByIndex.Values
                    .ToDictionary(
                        r => $"Sample_result_{r.SampleIndex}",
                        r => r.SampleName ?? string.Empty,
                        StringComparer.OrdinalIgnoreCase);

                BookmarkReplacer.Replace(mainPart!, sampleNames);

                foreach (var (sampleIndex, result) in resultByIndex)
                {
                    if (!summary.ResultCols.TryGetValue(sampleIndex, out var gridCol)) continue;

                    if (summary.LengthRow != null)
                    {
                        var cell = GetCellAtGridCol(summary.LengthRow, gridCol);
                        SetCellText(cell, result.WarpAverageText ?? string.Empty);
                    }

                    if (summary.WidthRow != null)
                    {
                        var cell = GetCellAtGridCol(summary.WidthRow, gridCol);
                        SetCellText(cell, result.WeftAverageText ?? string.Empty);
                    }
                }
            }

            mainPart!.Document.Save();
        }

        /* ============================================================
         * 读取
         * ============================================================ */

        private static Dim001RowInput ReadRowInput(DataRowRef rowRef, DataBlock block)
        {
            var originalText = GetCellText(GetCellAtGridCol(rowRef.Row, block.OriginalCol));
            var afterText = GetCellText(GetCellAtGridCol(rowRef.Row, block.AfterCol));

            return new Dim001RowInput(
                rowRef.Label,
                ParseDecimal(originalText, rowRef.Label, "Original"),
                ParseDecimal(afterText, rowRef.Label, "After Wash"));
        }

        private static decimal? ParseDecimal(string? raw, string rowLabel, string columnName)
        {
            if (string.IsNullOrWhiteSpace(raw)) return null;

            var text = raw.Trim();
            const NumberStyles styles = NumberStyles.AllowLeadingSign
                                        | NumberStyles.AllowDecimalPoint
                                        | NumberStyles.AllowLeadingWhite
                                        | NumberStyles.AllowTrailingWhite;

            if (decimal.TryParse(text, styles, CultureInfo.InvariantCulture, out var value))
                return value;

            throw new InvalidOperationException(
                $"DIM_001 无法解析数值：行 {rowLabel} 的 {columnName} 单元格内容为 \"{text}\"");
        }

        /* ============================================================
         * 布局定位
         * ============================================================ */

        private static List<DataBlock> LocateDataBlocks(Body body)
        {
            var blocks = new List<DataBlock>();
            var sampleIndex = 0;

            foreach (var table in body.Descendants<Table>())
            {
                var rows = table.Elements<TableRow>().ToList();
                if (rows.Count == 0) continue;

                var headerRowIndex = -1;
                List<GridCell> headerCells = new();

                for (var i = 0; i < rows.Count; i++)
                {
                    var cells = GetGridCells(rows[i]);
                    var norms = cells.Select(c => Normalize(GetCellText(c.Cell))).ToList();

                    if (norms.Any(n => n == "original") && norms.Any(n => n.StartsWith("after")))
                    {
                        headerRowIndex = i;
                        headerCells = cells;
                        break;
                    }
                }

                if (headerRowIndex < 0) continue;

                var infos = headerCells
                    .Select(c => new HeaderCellInfo(c, Normalize(GetCellText(c.Cell))))
                    .ToList();

                var originalPositions = Enumerable.Range(0, infos.Count)
                    .Where(i => infos[i].Norm == "original")
                    .ToList();

                if (originalPositions.Count == 0) continue;

                var warpRows = new List<DataRowRef>();
                var weftRows = new List<DataRowRef>();

                for (var i = headerRowIndex + 1; i < rows.Count; i++)
                {
                    var row = rows[i];
                    var label = GetCellText(GetCellAtGridCol(row, 0)).Trim();

                    if (label.StartsWith("Warp", StringComparison.OrdinalIgnoreCase))
                        warpRows.Add(new DataRowRef(label, row));
                    else if (label.StartsWith("Weft", StringComparison.OrdinalIgnoreCase))
                        weftRows.Add(new DataRowRef(label, row));
                }

                if (warpRows.Count == 0 && weftRows.Count == 0) continue;

                for (var g = 0; g < originalPositions.Count; g++)
                {
                    var start = originalPositions[g];
                    var end = g + 1 < originalPositions.Count ? originalPositions[g + 1] : infos.Count;

                    var segment = infos.Skip(start + 1).Take(end - start - 1).ToList();
                    var after = segment.FirstOrDefault(x => x.Norm.StartsWith("after"));
                    var shrinkage = segment.FirstOrDefault(x => x.Norm.Contains("shrinkage"));
                    var average = segment.FirstOrDefault(x => x.Norm.StartsWith("average"));

                    if (after == null)
                        throw new InvalidOperationException("DIM_001 模板数据表缺少 After Wash 列");
                    if (shrinkage == null)
                        throw new InvalidOperationException("DIM_001 模板数据表缺少 Shrinkage 列");

                    sampleIndex++;

                    blocks.Add(new DataBlock(
                        SampleIndex: sampleIndex,
                        SampleName: ReadSampleName(body, sampleIndex),
                        OriginalCol: infos[start].Cell.GridCol,
                        AfterCol: after.Cell.GridCol,
                        ShrinkageCol: shrinkage.Cell.GridCol,
                        AverageCol: average?.Cell.GridCol,
                        WarpRows: warpRows,
                        WeftRows: weftRows));
                }
            }

            return blocks;
        }

        private static SummaryLayout? LocateSummary(Body body)
        {
            foreach (var table in body.Descendants<Table>())
            {
                var bookmarks = table.Descendants<BookmarkStart>()
                    .Where(b => TryParseSampleResultIndex(b.Name?.Value, out _))
                    .ToList();

                if (bookmarks.Count == 0) continue;

                var rows = table.Elements<TableRow>().ToList();
                var resultCols = new Dictionary<int, int>();
                TableRow? bookmarkRow = null;

                foreach (var bookmark in bookmarks)
                {
                    if (!TryParseSampleResultIndex(bookmark.Name?.Value, out var index)) continue;

                    var row = bookmark.Ancestors<TableRow>().FirstOrDefault();
                    var cell = bookmark.Ancestors<TableCell>().FirstOrDefault();
                    if (row == null || cell == null) continue;

                    var gridCol = GetGridColOfCell(row, cell);
                    if (!gridCol.HasValue) continue;

                    bookmarkRow ??= row;
                    resultCols[index] = gridCol.Value;
                }

                if (bookmarkRow == null || resultCols.Count == 0) continue;

                TableRow? lengthRow = null;
                TableRow? widthRow = null;

                foreach (var row in rows)
                {
                    var rowText = Normalize(GetRowText(row));

                    if (lengthRow == null
                        && (rowText.Contains("lengthwise", StringComparison.Ordinal)
                            || rowText.Contains("经向", StringComparison.Ordinal)))
                    {
                        lengthRow = row;
                    }

                    if (widthRow == null
                        && (rowText.Contains("widthwise", StringComparison.Ordinal)
                            || rowText.Contains("纬向", StringComparison.Ordinal)))
                    {
                        widthRow = row;
                    }
                }

                return new SummaryLayout(resultCols, lengthRow, widthRow);
            }

            return null;
        }

        private static string ReadSampleName(Body body, int sampleIndex)
        {
            var bookmark = body.Descendants<BookmarkStart>()
                .FirstOrDefault(b => string.Equals(
                    b.Name?.Value,
                    $"Sample_data_{sampleIndex}",
                    StringComparison.OrdinalIgnoreCase));

            if (bookmark == null) return string.Empty;

            var cell = bookmark.Ancestors<TableCell>().FirstOrDefault();
            var text = (cell?.InnerText ?? string.Empty).Trim();

            var colon = text.IndexOf(':');
            if (colon < 0) colon = text.IndexOf('：');
            if (colon >= 0) text = text[(colon + 1)..].Trim();

            return text;
        }

        /* ============================================================
         * OpenXML 基础工具
         * ============================================================ */

        private static List<GridCell> GetGridCells(TableRow row)
        {
            var result = new List<GridCell>();
            var gridCol = 0;

            foreach (var cell in row.Elements<TableCell>())
            {
                var span = cell.TableCellProperties?.GridSpan?.Val?.Value ?? 1;
                if (span <= 0) span = 1;

                result.Add(new GridCell(cell, gridCol, span));
                gridCol += span;
            }

            return result;
        }

        private static TableCell? GetCellAtGridCol(TableRow row, int gridCol)
        {
            var current = 0;
            foreach (var cell in row.Elements<TableCell>())
            {
                var span = cell.TableCellProperties?.GridSpan?.Val?.Value ?? 1;
                if (span <= 0) span = 1;

                if (gridCol >= current && gridCol < current + span)
                    return cell;

                current += span;
            }

            return null;
        }

        private static int? GetGridColOfCell(TableRow row, TableCell target)
        {
            var current = 0;
            foreach (var cell in row.Elements<TableCell>())
            {
                if (ReferenceEquals(cell, target))
                    return current;

                var span = cell.TableCellProperties?.GridSpan?.Val?.Value ?? 1;
                if (span <= 0) span = 1;
                current += span;
            }

            return null;
        }

        private static string GetCellText(TableCell? cell)
        {
            if (cell == null) return string.Empty;
            return string.Concat(cell.Descendants<Text>().Select(t => t.Text));
        }

        private static string GetRowText(TableRow row)
            => string.Concat(row.Elements<TableCell>().Select(GetCellText));

        private static string Normalize(string? text)
        {
            if (string.IsNullOrEmpty(text)) return string.Empty;
            return new string(text.Where(c => !char.IsWhiteSpace(c)).ToArray()).ToLowerInvariant();
        }

        private static bool TryParseSampleResultIndex(string? name, out int index)
        {
            index = 0;
            const string prefix = "Sample_result_";
            if (string.IsNullOrWhiteSpace(name)
                || !name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                return false;

            return int.TryParse(name.AsSpan(prefix.Length), out index) && index > 0;
        }

        /// <summary>
        /// 写入单元格文本：保留模板首个 Run 的样式；空文本则只清空内容。
        /// </summary>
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

        private sealed record GridCell(TableCell Cell, int GridCol, int Span);

        private sealed record HeaderCellInfo(GridCell Cell, string Norm);

        private sealed record DataRowRef(string Label, TableRow Row);

        private sealed record DataBlock(
            int SampleIndex,
            string SampleName,
            int OriginalCol,
            int AfterCol,
            int ShrinkageCol,
            int? AverageCol,
            List<DataRowRef> WarpRows,
            List<DataRowRef> WeftRows);

        private sealed record SummaryLayout(
            IReadOnlyDictionary<int, int> ResultCols,
            TableRow? LengthRow,
            TableRow? WidthRow);
    }
}
