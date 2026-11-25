using System.Globalization;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using NX_lims_Softlines_Command_System.src.Application.Contract.DTOs.MmtContext;
using NX_lims_Softlines_Command_System.src.Application.Interface.MmtContext;
using NX_lims_Softlines_Command_System.src.Domain.Share.DependencyInject;
using NX_lims_Softlines_Command_System.src.Infrastructure.TemplateEngine;
using A = DocumentFormat.OpenXml.Drawing;
using DW = DocumentFormat.OpenXml.Drawing.Wordprocessing;
using PIC = DocumentFormat.OpenXml.Drawing.Pictures;

namespace NX_lims_Softlines_Command_System.src.Infrastructure.TemplateEngine.WordTemplateAdapter
{
    /// <summary>
    /// MMT 报告填充引擎 — 模板 PHY_AATCC195.docx / PHY_GB21655.2.docx（正文前 3 张表同构,
    /// 只有静态评级表行数不同, 引擎不碰那张表, 所以共用一套坐标）。
    ///
    /// 模板无书签, 只能按表序/行序定位; 坐标集中在文件底部的 <see cref="Mmt195Layout"/>,
    /// 模板改版只改常量。结构不符由 ValidateTemplate 抛异常, 不静默出歪表。
    ///
    /// 流程地图:
    ///   1. 打开 + 结构校验(4 张表 / 信息表 4 行×2 格且标签锚点对得上 / 结果表 11 行 / 行 1 标 WTT 等);
    ///   2. 表 0 R0C1 = 报告号(加粗 14pt, 同其它报告让号一眼可见);
    ///   3. 表 1(4 行×2 格) 标签和值在同一格, 在标签后追加值:
    ///      测试数量/测点/布料/样品半径 取记录头; 测试时间/进水时间/溶液质量/电导率 是固定常量;
    ///      值为空时不动该格(保留标签);
    ///   4. 表 2 行 1–8(六格行) 填 cells[2..5] = 均值, 均值, 等级, 等级;
    ///      行 9–10(五格行, 列 0+1 合并) 填 cells[1..4] = 均值, 均值, 等级, 等级;
    ///      两组列填同一份数据;
    ///   5. 表 3(评级标准对照表) 一个字不动;
    ///   6. 页眉 header2(含 "Test Report No.") R1C1 = 报告号、R2C1 = 日期;
    ///      header1 是 Form Code, 按文字定位天然跳过;
    ///   7. 页脚 footer1/footer3(含 %RH) R1 末两格 = 温度 / 湿度(照 DryingRate 的横线补齐写法);
    ///   8. 评级柱状图 PNG 塞进结果表之后的**第一个空段落**, 不新建段落 —
    ///      否则空段落块数量变化, 评级表位置漂移;
    ///   9. 保存。
    ///
    /// </summary>
    public class MmtDocxEngine : IMmtDocxEngine, IScopedDependency
    {
        /// <inheritdoc />
        public void FillReport(string filePath, MmtReportFillModel model)
        {
            using var doc = WordprocessingDocument.Open(filePath, true);
            var (title, info, result) = ValidateTemplate(doc);

            // ── 表 0: 报告号 ──
            var titleRow = Row(title, Mmt195Layout.ReportNumberRow)!;
            SetCellText(titleRow.Elements<TableCell>().ElementAtOrDefault(Mmt195Layout.ReportNumberCell),
                model.ReportNumber, bold: true,
                fontSizeHalfPoints: Mmt195Layout.ReportNumberFontSizeHalfPoints);

            // ── 表 1: 记录头信息(标签后追加值) ──
            FillInfoTable(info, model);

            // ── 表 2: 十行数值 + 等级 ──
            // 行 1–8: [大类 | 指标 | 均值 | 均值 | 等级 | 等级]
            var surfaceRows = new (int Row, string Surface, string Indicator, double Value)[]
            {
                (1, MmtReportGradeKeys.Top,    MmtReportGradeKeys.WettingTime,                model.WtTop),
                (2, MmtReportGradeKeys.Bottom, MmtReportGradeKeys.WettingTime,                model.WtBottom),
                (3, MmtReportGradeKeys.Top,    MmtReportGradeKeys.AbsorptionRate,             model.ArTop),
                (4, MmtReportGradeKeys.Bottom, MmtReportGradeKeys.AbsorptionRate,             model.ArBottom),
                (5, MmtReportGradeKeys.Top,    MmtReportGradeKeys.MaxWettedRadius,            model.MwrTop),
                (6, MmtReportGradeKeys.Bottom, MmtReportGradeKeys.MaxWettedRadius,            model.MwrBottom),
                (7, MmtReportGradeKeys.Top,    MmtReportGradeKeys.SpreadingSpeed,             model.SsTop),
                (8, MmtReportGradeKeys.Bottom, MmtReportGradeKeys.SpreadingSpeed,             model.SsBottom)
            };

            foreach (var (rowIndex, surface, indicator, value) in surfaceRows)
            {
                var row = Row(result, rowIndex)
                    ?? throw new InvalidOperationException($"MMT 模板结果表缺 R{rowIndex} 行");
                string text = FormatValue(value);
                string grade = FormatGrade(GradeOf(model, surface, indicator));
                SetCellText(row.Elements<TableCell>().ElementAtOrDefault(Mmt195Layout.SurfaceValueFirstCell + 0), text);
                SetCellText(row.Elements<TableCell>().ElementAtOrDefault(Mmt195Layout.SurfaceValueFirstCell + 1), text);
                SetCellText(row.Elements<TableCell>().ElementAtOrDefault(Mmt195Layout.SurfaceValueFirstCell + 2), grade);
                SetCellText(row.Elements<TableCell>().ElementAtOrDefault(Mmt195Layout.SurfaceValueFirstCell + 3), grade);
            }

            // 行 9–10: 列 0+1 合并 → 只有 5 格, 值从 cells[1] 起
            // 单向传递指数 / 综合传递指数只有一行值, 两个表面等级相同(评级服务对同一个数出两行)
            var combinedRows = new (int Row, string Indicator, double Value)[]
            {
                (9,  MmtReportGradeKeys.OneWayTransport,          model.Aopi),
                (10, MmtReportGradeKeys.OverallMoistureManagement, model.Ommc)
            };

            foreach (var (rowIndex, indicator, value) in combinedRows)
            {
                var row = Row(result, rowIndex)
                    ?? throw new InvalidOperationException($"MMT 模板结果表缺 R{rowIndex} 行");
                string text = FormatValue(value);
                string grade = FormatGrade(GradeOf(model, MmtReportGradeKeys.Top, indicator));
                SetCellText(row.Elements<TableCell>().ElementAtOrDefault(Mmt195Layout.CombinedValueFirstCell + 0), text);
                SetCellText(row.Elements<TableCell>().ElementAtOrDefault(Mmt195Layout.CombinedValueFirstCell + 1), text);
                SetCellText(row.Elements<TableCell>().ElementAtOrDefault(Mmt195Layout.CombinedValueFirstCell + 2), grade);
                SetCellText(row.Elements<TableCell>().ElementAtOrDefault(Mmt195Layout.CombinedValueFirstCell + 3), grade);
            }

            // ── 页眉: 报告号 + 日期 ──
            FillHeader(doc, model);

            // ── 页脚: 温度 / 湿度 ──
            FillFooters(doc, model);

            // ── 评级柱状图: 结果表与评级表之间 ──
            if (model.ChartPng is { Length: > 0 })
                InsertChartAfterResultTable(doc, result, model.ChartPng);

            doc.MainDocumentPart?.Document?.Save();
        }

        /// <summary>
        /// 结构校验并返回标题/信息/结果三张表(评级表只校验存在)。任何一项不符立即抛 ——
        /// 坐标对不上时宁可报告生成失败, 也不把错位文档发给实验室。
        /// </summary>
        private static (Table Title, Table Info, Table Result) ValidateTemplate(WordprocessingDocument doc)
        {
            var body = doc.MainDocumentPart?.Document?.Body
                ?? throw new InvalidOperationException("MMT 模板正文缺失");
            var tables = body.Elements<Table>().ToList();

            if (tables.Count < Mmt195Layout.RequiredTableCount)
                throw new InvalidOperationException(
                    $"MMT 模板表数不足(应 ≥ {Mmt195Layout.RequiredTableCount}, 实际 {tables.Count})");

            var title = tables[Mmt195Layout.TitleTableIndex];
            var info = tables[Mmt195Layout.InfoTableIndex];
            var result = tables[Mmt195Layout.ResultTableIndex];

            var titleRow = Row(title, Mmt195Layout.ReportNumberRow);
            if (titleRow == null || titleRow.Elements<TableCell>().Count() <= Mmt195Layout.ReportNumberCell)
                throw new InvalidOperationException("MMT 模板标题表 R0 应有[标签|值]两格(报告号)");

            // 信息表: 4 行×2 格, 标签和值同格; 行/格被增删后值会写错地方, 必须对标签字面
            var infoRows = info.Elements<TableRow>().ToList();
            if (infoRows.Count < Mmt195Layout.InfoRowCount)
                throw new InvalidOperationException(
                    $"MMT 模板信息表行数应为 {Mmt195Layout.InfoRowCount}, 实际 {infoRows.Count}");

            foreach (var (rowIndex, cellIndex, label) in Mmt195Layout.InfoLabels)
            {
                var cell = infoRows[rowIndex].Elements<TableCell>().ElementAtOrDefault(cellIndex);
                if (cell == null)
                    throw new InvalidOperationException($"MMT 模板信息表 R{rowIndex} 缺第 {cellIndex + 1} 格");
                if (cell.InnerText.IndexOf(label, StringComparison.Ordinal) < 0)
                    throw new InvalidOperationException(
                        $"MMT 模板信息表 R{rowIndex}C{cellIndex} 不是「{label}」(表结构可能已变)");
            }

            var rows = result.Elements<TableRow>().ToList();
            if (rows.Count != Mmt195Layout.ResultTableRowCount)
                throw new InvalidOperationException(
                    $"MMT 模板结果表行数应为 {Mmt195Layout.ResultTableRowCount}, 实际 {rows.Count}");

            // AATCC 版 R1 标 "WTT", GB 版标 "浸湿时间"; 两种都认, 用来锁列序
            var probeText = rows[Mmt195Layout.ProbeRow].InnerText;
            if (probeText.IndexOf("WTT", StringComparison.OrdinalIgnoreCase) < 0
                && probeText.IndexOf("浸湿时间", StringComparison.Ordinal) < 0)
                throw new InvalidOperationException("MMT 模板结果表 R1 不是浸湿时间行(列序可能已变)");

            if (rows[Mmt195Layout.LastSurfaceRow].Elements<TableCell>().Count() <
                Mmt195Layout.SurfaceValueFirstCell + Mmt195Layout.ValuesPerIndicator)
                throw new InvalidOperationException("MMT 模板结果表 R1–R8 应有 6 格(值/值/等级/等级)");

            for (int i = Mmt195Layout.FirstCombinedRow; i <= Mmt195Layout.LastCombinedRow; i++)
                if (rows[i].Elements<TableCell>().Count() <
                    Mmt195Layout.CombinedValueFirstCell + Mmt195Layout.ValuesPerIndicator)
                    throw new InvalidOperationException($"MMT 模板结果表 R{i} 应有 5 格(列 0+1 合并)");

            return (title, info, result);
        }

        /// <summary>
        /// 表 1(记录头信息): 每格是「标签：」文本, 值追加在同一格标签之后。
        /// 值为 null/空 时不动该格(保留标签)。测试时间/进水时间/溶液质量/电导率是固定常量。
        /// </summary>
        private static void FillInfoTable(Table info, MmtReportFillModel model)
        {
            AppendCellValue(Cell(info, Mmt195Layout.InfoSpecimenCount), model.SpecimenCount > 0
                ? model.SpecimenCount.ToString(CultureInfo.InvariantCulture) : null);
            AppendCellValue(Cell(info, Mmt195Layout.InfoSampleNo), model.SampleNo);
            AppendCellValue(Cell(info, Mmt195Layout.InfoMaterial), model.Material);
            AppendCellValue(Cell(info, Mmt195Layout.InfoSpecimenRadius),
                model.SpecimenRadiusMm?.ToString("0.##", CultureInfo.InvariantCulture));
            AppendCellValue(Cell(info, Mmt195Layout.InfoTestTime), Mmt195Layout.TestTimeText);
            AppendCellValue(Cell(info, Mmt195Layout.InfoIntakeTime), Mmt195Layout.IntakeTimeText);
            AppendCellValue(Cell(info, Mmt195Layout.InfoSolutionMass), Mmt195Layout.SolutionMassText);
            AppendCellValue(Cell(info, Mmt195Layout.InfoConductivity), Mmt195Layout.ConductivityText);
        }

        private static TableCell? Cell(Table table, (int Row, int Cell) position)
            => Row(table, position.Row)?.Elements<TableCell>().ElementAtOrDefault(position.Cell);

        /// <summary>
        /// 在单元格已有段落末尾追加一个值 run, 样式沿用标签 run(不重写标签, 免得丢掉标签分段格式)。
        /// </summary>
        private static void AppendCellValue(TableCell? cell, string? value)
        {
            if (cell == null || string.IsNullOrWhiteSpace(value)) return;

            var para = cell.Elements<Paragraph>().FirstOrDefault();
            if (para == null) { para = new Paragraph(); cell.Append(para); }

            var refRun = cell.Descendants<Run>().FirstOrDefault(r => r.RunProperties != null)
                         ?? cell.Descendants<Run>().FirstOrDefault();
            var rp = refRun?.RunProperties?.CloneNode(true) as RunProperties ?? new RunProperties();

            var run = new Run(rp);
            run.Append(new Text(value));
            para.Append(run);
        }

        /// <summary>
        /// 页眉: 找文字含 "Test Report No." 的 header 部件(本模板为 header2; header1 是 Form Code),
        /// 表内 R1C1 = 报告号、R2C1 = 日期。找不到该页眉不抛(只是缺页眉); 找到了但结构不符则抛。
        /// </summary>
        private static void FillHeader(WordprocessingDocument doc, MmtReportFillModel model)
        {
            var headerPart = doc.MainDocumentPart?.HeaderParts
                .FirstOrDefault(fp => fp.Header?.InnerText.Contains("Test Report No.", StringComparison.OrdinalIgnoreCase) == true);
            var header = headerPart?.Header;
            if (header == null) return;

            var table = header.Elements<Table>().FirstOrDefault();
            if (table == null)
                throw new InvalidOperationException("MMT 模板页眉缺报告号表");

            var reportRow = Row(table, Mmt195Layout.HeaderReportNumberRow);
            var datedRow = Row(table, Mmt195Layout.HeaderDatedRow);
            if (reportRow == null || datedRow == null
                || reportRow.Elements<TableCell>().Count() <= Mmt195Layout.HeaderValueCell
                || datedRow.Elements<TableCell>().Count() <= Mmt195Layout.HeaderValueCell)
                throw new InvalidOperationException("MMT 模板页眉报告号/日期行结构不符");

            SetCellText(reportRow.Elements<TableCell>().ElementAt(Mmt195Layout.HeaderValueCell), model.ReportNumber);
            SetCellText(datedRow.Elements<TableCell>().ElementAt(Mmt195Layout.HeaderValueCell), model.TestDateText);

            header.Save();
        }

        /// <summary>
        /// 页脚: footer1(默认) 与 footer3(第二节) 同构, 两个都填。
        /// 定位靠 "%RH" 文本(该标记只在目标部件出现); 温度/湿度为 null 时不动该格, 保留模板横线。
        /// </summary>
        private static void FillFooters(WordprocessingDocument doc, MmtReportFillModel model)
        {
            if (doc.MainDocumentPart == null) return;

            foreach (var footerPart in doc.MainDocumentPart.FooterParts)
            {
                var footer = footerPart.Footer;
                if (footer == null || !footer.InnerText.Contains("%RH", StringComparison.OrdinalIgnoreCase))
                    continue;

                var table = footer.Elements<Table>().FirstOrDefault()
                    ?? throw new InvalidOperationException("MMT 模板页脚缺温湿度表");
                var row = Row(table, Mmt195Layout.FooterValueRow)
                    ?? throw new InvalidOperationException("MMT 模板页脚温湿度表缺 R1 行");
                var cells = row.Elements<TableCell>().ToList();
                if (cells.Count <= Mmt195Layout.FooterHumidityCell)
                    throw new InvalidOperationException("MMT 模板页脚温湿度表 R1 格数不足(应含温度/湿度格)");

                WriteFooterValue(cells[Mmt195Layout.FooterTemperatureCell], model.TemperatureText, "°C");
                WriteFooterValue(cells[Mmt195Layout.FooterHumidityCell], model.HumidityText, "%RH");

                footer.Save();
            }
        }

        /// <summary>
        /// 把柱状图 PNG 塞进结果表之后的第一个空段落(现模板 body 下标 11)。
        /// 不新建段落: 空段落块数量一变, 后面的评级表位置就会漂移。
        /// </summary>
        private static void InsertChartAfterResultTable(WordprocessingDocument doc, Table result, byte[] png)
        {
            var mainPart = doc.MainDocumentPart
                ?? throw new InvalidOperationException("AATCC195 文档主部件缺失");

            // 结果表与评级表之间的空段落(只有 pPr, 没有 run)
            Paragraph? anchor = null;
            for (OpenXmlElement? node = result.NextSibling(); node != null; node = node.NextSibling())
            {
                if (node is Table) break;              // 已到评级表, 不再往后找
                if (node is Paragraph p && !p.Descendants<Run>().Any()) { anchor = p; break; }
            }
            if (anchor == null)
                throw new InvalidOperationException("MMT 模板结果表与评级表之间没有可用空段落插入柱状图");

            var imagePart = mainPart.AddImagePart(ImagePartType.Png);
            using (var ms = new MemoryStream(png))
                imagePart.FeedData(ms);
            string relId = mainPart.GetIdOfPart(imagePart);

            var drawing = CreateChartDrawing(relId, "MmtGradeChart", NextDrawingId(doc),
                Mmt195Layout.ChartWidthEmu, Mmt195Layout.ChartHeightEmu);

            anchor.Append(new Run(new RunProperties(new NoProof()), drawing));
        }

        /// <summary>全文档(正文 + 页眉 + 页脚)最大 docPr Id + 1 —— 图片 id 重复会让 Word 报文档损坏。</summary>
        private static uint NextDrawingId(WordprocessingDocument doc)
        {
            var mainPart = doc.MainDocumentPart;
            var ids = new List<uint>();
            if (mainPart?.Document?.Body is { } body)
                ids.AddRange(body.Descendants<DW.DocProperties>().Select(p => p.Id?.Value ?? 0u));
            foreach (var hp in mainPart?.HeaderParts ?? Enumerable.Empty<HeaderPart>())
                if (hp.Header != null)
                    ids.AddRange(hp.Header.Descendants<DW.DocProperties>().Select(p => p.Id?.Value ?? 0u));
            foreach (var fp in mainPart?.FooterParts ?? Enumerable.Empty<FooterPart>())
                if (fp.Footer != null)
                    ids.AddRange(fp.Footer.Descendants<DW.DocProperties>().Select(p => p.Id?.Value ?? 0u));
            return ids.Count == 0 ? 1u : ids.Max() + 1u;
        }

        /// <summary>评级查表: (surface, indicator) → 1–5。缺失时 1 级(与柱状图同口径), 不抛。</summary>
        private static int GradeOf(MmtReportFillModel model, string surface, string indicator)
        {
            if (model.Grades.TryGetValue((surface, indicator), out int grade) && grade > 0)
                return grade;
            return 1;
        }

        /// <summary>数值格格式: 恒两位小数 + InvariantCulture(避免服务器区域把小数点写成逗号)。</summary>
        private static string FormatValue(double value)
            => value.ToString("0.00", CultureInfo.InvariantCulture);

        private static string FormatGrade(int grade)
            => grade.ToString(CultureInfo.InvariantCulture);

        /// <summary>
        /// 写页脚温湿度格: 数值居中于整条横线并加下划线(视觉上写在横线上),
        /// 两侧用 _ 补足到模板原长, 单位后缀无下划线跟在行尾。
        /// 照抄 DryingRateDocxEngine.WriteFooterValue —— 两份 TÜV 模板页脚结构一致。
        /// </summary>
        private static void WriteFooterValue(TableCell? cell, string? value, string unit)
        {
            if (cell == null || string.IsNullOrWhiteSpace(value)) return;

            value = value.Trim();
            bool hasOwnUnit = unit switch
            {
                "°C" => value.EndsWith('℃') || value.EndsWith("°C", StringComparison.OrdinalIgnoreCase),
                "%RH" => value.EndsWith("%RH", StringComparison.OrdinalIgnoreCase) || value.EndsWith('%'),
                _ => false
            };

            // 原格横线长(_ 个数)必须先取: 整格清空后就没参照了
            int blankCols = cell.InnerText.Count(ch => ch == '_');
            int pad = Math.Max(0, blankCols - value.Length);
            int lead = pad / 2, trail = pad - lead;

            var refRun = cell.Descendants<Run>().FirstOrDefault(r => r.RunProperties != null)
                         ?? cell.Descendants<Run>().FirstOrDefault();
            var rp = refRun?.RunProperties?.CloneNode(true) as RunProperties;

            var paragraphs = cell.Elements<Paragraph>().ToList();
            for (int i = 1; i < paragraphs.Count; i++) paragraphs[i].Remove();
            var para = paragraphs.FirstOrDefault();
            if (para == null) { para = new Paragraph(); cell.Append(para); }
            foreach (var run in para.Elements<Run>().ToList()) run.Remove();

            if (lead > 0) para.Append(BuildPadRun(rp, lead));

            var valRun = new Run((rp ?? new RunProperties()).CloneNode(true) as RunProperties ?? new RunProperties());
            valRun.RunProperties!.Underline = new Underline { Val = UnderlineValues.Single };
            valRun.Append(new Text(value));
            para.Append(valRun);

            if (trail > 0) para.Append(BuildPadRun(rp, trail));

            if (!hasOwnUnit)
            {
                var sfxRun = new Run((rp ?? new RunProperties()).CloneNode(true) as RunProperties ?? new RunProperties());
                sfxRun.Append(new Text(unit));
                para.Append(sfxRun);
            }
        }

        private static Run BuildPadRun(RunProperties? rp, int count)
        {
            var padRp = (rp ?? new RunProperties()).CloneNode(true) as RunProperties ?? new RunProperties();
            padRp.Underline?.Remove();
            var padRun = new Run(padRp);
            padRun.Append(new Text(new string('_', count)));
            return padRun;
        }

        private static Drawing CreateChartDrawing(
            string relationshipId, string imageName, uint id, long widthEmu, long heightEmu)
        {
            return new Drawing(
                new DW.Inline(
                    new DW.Extent { Cx = widthEmu, Cy = heightEmu },
                    new DW.EffectExtent { LeftEdge = 0L, TopEdge = 0L, RightEdge = 0L, BottomEdge = 0L },
                    new DW.DocProperties { Id = id, Name = imageName },
                    new DW.NonVisualGraphicFrameDrawingProperties(
                        new A.GraphicFrameLocks { NoChangeAspect = true }
                    ),
                    new A.Graphic(
                        new A.GraphicData(
                            new PIC.Picture(
                                new PIC.NonVisualPictureProperties(
                                    new PIC.NonVisualDrawingProperties { Id = id, Name = $"{imageName}.png" },
                                    new PIC.NonVisualPictureDrawingProperties()
                                ),
                                new PIC.BlipFill(
                                    new A.Blip { Embed = relationshipId },
                                    new A.Stretch(new A.FillRectangle())
                                ),
                                new PIC.ShapeProperties(
                                    new A.Transform2D(
                                        new A.Offset { X = 0L, Y = 0L },
                                        new A.Extents { Cx = widthEmu, Cy = heightEmu }
                                    ),
                                    new A.PresetGeometry(new A.AdjustValueList())
                                    { Preset = A.ShapeTypeValues.Rectangle }
                                )
                            )
                        )
                        { Uri = "http://schemas.openxmlformats.org/drawingml/2006/picture" }
                    )
                )
                {
                    DistanceFromTop = 0, DistanceFromBottom = 0,
                    DistanceFromLeft = 0, DistanceFromRight = 0
                }
            );
        }

        /// <summary>
        /// 写单元格文本, 保留原样式(照抄 DryingRateDocxEngine.SetCellText)。
        /// 先抓样式源再删 run(顺序反了就取不到格式); 样式源最后一档是段标记 rPr ——
        /// 本模板报告号格正是空段落 + 段标记带 Arial/黑体, 靠这一档保住字体。
        /// </summary>
        private static void SetCellText(TableCell? cell, string? text, bool bold = false, int? fontSizeHalfPoints = null)
        {
            if (cell == null) return;

            var refRun = cell.Descendants<Run>().FirstOrDefault(r => r.RunProperties != null)
                         ?? cell.Descendants<Run>().FirstOrDefault();
            var rp = refRun?.RunProperties?.CloneNode(true) as RunProperties
                     ?? CopyParagraphMarkRunProperties(cell.Elements<Paragraph>().FirstOrDefault()
                            ?.ParagraphProperties?.GetFirstChild<ParagraphMarkRunProperties>())
                     ?? new RunProperties();

            if (bold) WordEditEngine.MakeBold(rp);
            if (fontSizeHalfPoints != null) WordEditEngine.SetFontSize(rp, fontSizeHalfPoints.Value);

            var paragraphs = cell.Elements<Paragraph>().ToList();
            for (int i = 1; i < paragraphs.Count; i++) paragraphs[i].Remove();
            var para = paragraphs.FirstOrDefault();
            if (para == null) { para = new Paragraph(); cell.Append(para); }

            foreach (var run in para.Elements<Run>().ToList()) run.Remove();
            if (string.IsNullOrEmpty(text)) return;

            var newRun = new Run(rp);
            para.Append(newRun);
            TextRunHelper.InsertTextWithLineBreaks(text, newRun);
        }

        /// <summary>段标记 rPr(ParagraphMarkRunProperties) → run 的 RunProperties(逐个子元素克隆, 保序)。</summary>
        private static RunProperties? CopyParagraphMarkRunProperties(ParagraphMarkRunProperties? mark)
        {
            if (mark == null) return null;
            var rp = new RunProperties();
            foreach (var child in mark.ChildElements)
                rp.Append(child.CloneNode(true));
            return rp;
        }

        private static TableRow? Row(Table? t, int i)
            => t?.Elements<TableRow>().ElementAtOrDefault(i);

        /// <summary>PHY_AATCC195.docx 模板坐标 —— 模板改版只改这里。即交付给实验室的模板契约。</summary>
        private static class Mmt195Layout
        {
            /// <summary>至少要有 标题表 / 信息表 / 结果表 / 评级标准表 四张</summary>
            public const int RequiredTableCount = 4;

            public const int TitleTableIndex = 0;
            public const int InfoTableIndex = 1;
            public const int ResultTableIndex = 2;
            public const int GradingTableIndex = 3;   // 静态表, 不填也不动

            // 表 1(记录头信息): 4 行×2 格, 每格 = 「标签：」+ 追加值
            public const int InfoRowCount = 4;
            public static readonly (int Row, int Cell) InfoSpecimenCount = (0, 0);
            public static readonly (int Row, int Cell) InfoSampleNo = (0, 1);
            public static readonly (int Row, int Cell) InfoMaterial = (1, 0);
            public static readonly (int Row, int Cell) InfoSpecimenRadius = (1, 1);
            public static readonly (int Row, int Cell) InfoTestTime = (2, 0);
            public static readonly (int Row, int Cell) InfoIntakeTime = (2, 1);
            public static readonly (int Row, int Cell) InfoSolutionMass = (3, 0);
            public static readonly (int Row, int Cell) InfoConductivity = (3, 1);

            /// <summary>测试时间/进水时间/溶液质量/电导率固定值(旧软件「特定参数」面板, 不落库不参与计算)</summary>
            public const string TestTimeText = "120s";
            public const string IntakeTimeText = "20s";
            public const string SolutionMassText = "0.22g或0.2g";
            public const string ConductivityText = "16mS";

            /// <summary>信息表标签锚点(行、格、标签字面), ValidateTemplate 用它挡结构漂移</summary>
            public static readonly (int Row, int Cell, string Label)[] InfoLabels =
            {
                (InfoSpecimenCount.Row, InfoSpecimenCount.Cell, "测试数量"),
                (InfoSampleNo.Row, InfoSampleNo.Cell, "测点"),
                (InfoMaterial.Row, InfoMaterial.Cell, "布料"),
                (InfoSpecimenRadius.Row, InfoSpecimenRadius.Cell, "样品半径"),
                (InfoTestTime.Row, InfoTestTime.Cell, "测试时间"),
                (InfoIntakeTime.Row, InfoIntakeTime.Cell, "进水时间"),
                (InfoSolutionMass.Row, InfoSolutionMass.Cell, "溶液质量"),
                (InfoConductivity.Row, InfoConductivity.Cell, "电导率")
            };

            // 表 0: [Test Report Number: | 值]
            public const int ReportNumberRow = 0;
            public const int ReportNumberCell = 1;

            // 表 2: R1–R8 六格行(值在 cells[2..5]); R9–R10 五格行(列 0+1 合并, 值在 cells[1..4])
            public const int ResultTableRowCount = 11;
            public const int ProbeRow = 1;                 // WTT 行, 用来校验列序
            public const int LastSurfaceRow = 8;           // SSB
            public const int SurfaceValueFirstCell = 2;
            public const int FirstCombinedRow = 9;         // AOPI
            public const int LastCombinedRow = 10;         // OMMC
            public const int CombinedValueFirstCell = 1;

            /// <summary>每个指标写 4 格: 均值(As Received), 均值(After laundering), 等级, 等级</summary>
            public const int ValuesPerIndicator = 4;

            /// <summary>报告号字号(半磅): 28 = 14pt(同其它报告, 让报告号压过 12pt 标签)</summary>
            public const int ReportNumberFontSizeHalfPoints = 28;

            // 页眉(header2): R1 [Test Report No. | 值], R2 [Dated | 值]
            public const int HeaderReportNumberRow = 1;
            public const int HeaderDatedRow = 2;
            public const int HeaderValueCell = 1;

            // 页脚(footer1/footer3): R1 末两格
            public const int FooterValueRow = 1;
            public const int FooterTemperatureCell = 2;
            public const int FooterHumidityCell = 3;

            // 柱状图尺寸(EMU, 1cm = 360000): 14cm × 7cm, 与 1400×700 px 画布同 2:1
            public const long ChartWidthEmu = 14 * 360000L;
            public const long ChartHeightEmu = 7 * 360000L;
        }
    }
}
