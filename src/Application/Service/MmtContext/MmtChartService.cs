using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using NX_lims_Softlines_Command_System.src.Application.Contract.DTOs.MmtContext;

namespace NX_lims_Softlines_Command_System.src.Application.Service.MmtContext;

/// <summary>
/// MMT 报告评级柱状图 PNG —— System.Drawing（Windows-only；本系统部署即 Windows）。
/// 纯函数：12 行评级 → PNG 字节，无状态、无 IO、无依赖注入。
///
/// 样式照用户 2026-11-02 指定的 Excel 图：标题「性能指标分级」、X 轴六个项目、Y 轴「等级」0–6、
/// 每组两根柱（蓝 = 浸水面指标 / 橙 = 渗水面指标）、图例右上角。
/// 六个分类**一律两根柱**；单向传递指数 / 综合传递指数是合成指标，两表面等级相同 → 两根等高柱
/// （用户 2026-11-03 更正：2026-11-02 曾改成只画一根，已回退）。
/// 与原软件的关系: 原软件 RDLC 报告只有两张数据表、没有图, 这张柱状图是新系统的设计元素。
/// 不引用 DryingRateChartService: 那个渲染器是折线专用(private, 且配色/坐标范围按曲线设计), 复用要改它的私有契约。
///
/// 空记录（legacy_tabulated）照出: 评级全 1 级 → 每组两根等高柱, 不返回 null。
/// </summary>
public static class MmtChartService
{
    /// <summary>画布尺寸（px）。引擎按 14cm×7cm 框缩放嵌入（同 2:1）。</summary>
    private const int Width = 1400;
    private const int Height = 700;
    private const int MarginLeft = 110;
    private const int MarginRight = 60;
    private const int MarginTop = 90;
    private const int MarginBottom = 110;

    /// <summary>Y 轴上限/刻度数：等级 1–5，轴画到 6 让最高柱上方留白。</summary>
    private const int MaxGrade = 6;

    /// <summary>同组两根柱之间的间隙（px）</summary>
    private const float BarGap = 10f;

    /// <summary>柱宽占每组槽位的比例（其余留组间空白）</summary>
    private const float GroupWidthRatio = 0.60f;

    /// <summary>浸水面指标（蓝）</summary>
    private static readonly Color TopColor = Color.FromArgb(68, 114, 196);

    /// <summary>渗水面指标（橙）</summary>
    private static readonly Color BottomColor = Color.FromArgb(237, 125, 49);

    /// <summary>网格线</summary>
    private static readonly Color GridColor = Color.FromArgb(217, 217, 217);

    /// <summary>坐标轴</summary>
    private static readonly Color AxisColor = Color.FromArgb(140, 140, 140);

    /// <summary>X 轴六个项目（顺序照用户给的效果图）</summary>
    private static readonly (string Name, string Indicator)[] Categories =
    {
        ("浸湿时间", MmtReportGradeKeys.WettingTime),
        ("吸水速率", MmtReportGradeKeys.AbsorptionRate),
        ("浸湿半径", MmtReportGradeKeys.MaxWettedRadius),
        ("扩散速率", MmtReportGradeKeys.SpreadingSpeed),
        ("单向传递指数", MmtReportGradeKeys.OneWayTransport),
        ("综合传递指数", MmtReportGradeKeys.OverallMoistureManagement)
    };

    /// <summary>
    /// 渲染「性能指标分级」柱状图。
    /// grades 为 null / 空 → 按全 1 级画（空记录照出，不抛异常）。
    /// </summary>
    public static byte[] RenderGradeChart(
        IReadOnlyDictionary<(string Surface, string Indicator), int>? grades)
    {
        int plotWidth = Width - MarginLeft - MarginRight;
        int plotHeight = Height - MarginTop - MarginBottom;

        // 数据坐标 → 屏幕坐标：柱高 = 等级 / 上限 × 绘图区高（0 基线在绘图区下沿）
        float BarTop(int grade) => MarginTop + plotHeight - plotHeight * (grade / (float)MaxGrade);

        using var bitmap = new Bitmap(Width, Height);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.Clear(Color.White);

            using var titleFont = CreateFont(34f, FontStyle.Bold);
            using var axisTitleFont = CreateFont(22f, FontStyle.Regular);
            using var tickFont = CreateFont(18f, FontStyle.Regular);
            using var legendFont = CreateFont(18f, FontStyle.Regular);
            using var gridPen = new Pen(GridColor, 1f);
            using var axisPen = new Pen(AxisColor, 1.5f);

            // ── 标题（居中）──
            using (var centered = new StringFormat { Alignment = StringAlignment.Center })
                g.DrawString("性能指标分级", titleFont, Brushes.Black,
                    new RectangleF(0, 20, Width, 46), centered);

            // ── Y 轴：0–6，整数刻度 + 浅灰网格 ──
            using (var right = new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center })
            {
                for (int k = 0; k <= MaxGrade; k++)
                {
                    float y = MarginTop + plotHeight - plotHeight * (k / (float)MaxGrade);
                    g.DrawLine(gridPen, MarginLeft, y, MarginLeft + plotWidth, y);
                    g.DrawString(k.ToString(), tickFont, Brushes.Black,
                        new RectangleF(0, y - 14, MarginLeft - 14, 28), right);
                }
            }

            // ── 坐标轴（左 + 下）──
            g.DrawLine(axisPen, MarginLeft, MarginTop, MarginLeft, MarginTop + plotHeight);
            g.DrawLine(axisPen, MarginLeft, MarginTop + plotHeight, MarginLeft + plotWidth, MarginTop + plotHeight);

            // ── 柱：每组两根并列 ──
            float slot = plotWidth / (float)Categories.Length;
            float groupWidth = slot * GroupWidthRatio;
            float barWidth = (groupWidth - BarGap) / 2f;

            using var topBrush = new SolidBrush(TopColor);
            using var bottomBrush = new SolidBrush(BottomColor);

            for (int i = 0; i < Categories.Length; i++)
            {
                var (name, indicator) = Categories[i];
                int topGrade = ResolveGrade(grades, MmtReportGradeKeys.Top, indicator);
                int bottomGrade = ResolveGrade(grades, MmtReportGradeKeys.Bottom, indicator);

                float groupLeft = MarginLeft + slot * i + (slot - groupWidth) / 2f;

                // 先浸水面（蓝）、后渗水面（橙），与图例顺序一致；每类都是两根。
                // 合成指标两表面等级相同，因此两根等高。
                foreach (var (left, grade, brush) in new[]
                         {
                             (groupLeft, topGrade, topBrush),
                             (groupLeft + barWidth + BarGap, bottomGrade, bottomBrush)
                         })
                {
                    float top = BarTop(grade);
                    g.FillRectangle(brush, left, top, barWidth, MarginTop + plotHeight - top);
                }

                // X 轴分类标签
                using (var format = new StringFormat
                       {
                           Alignment = StringAlignment.Center,
                           LineAlignment = StringAlignment.Near,
                           Trimming = StringTrimming.None
                       })
                {
                    g.DrawString(name, tickFont, Brushes.Black,
                        new RectangleF(MarginLeft + slot * i, MarginTop + plotHeight + 12, slot, 26), format);
                }
            }

            // ── 轴标题：X「项目」居中在分类标签下方；Y「等级」竖排在左侧 ──
            using (var centered = new StringFormat { Alignment = StringAlignment.Center })
                g.DrawString("项目", axisTitleFont, Brushes.Black,
                    new RectangleF(MarginLeft, MarginTop + plotHeight + 48, plotWidth, 30), centered);

            var state = g.Save();
            g.TranslateTransform(34, MarginTop + plotHeight / 2f);
            g.RotateTransform(-90);
            using (var centered = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                g.DrawString("等级", axisTitleFont, Brushes.Black,
                    new RectangleF(-plotWidth / 2f, -14, plotWidth, 28), centered);
            g.Restore(state);

            // ── 图例：右上角（色块 + 文字），照 Excel 默认位置 ──
            DrawLegend(g, legendFont, new[]
            {
                ("浸水面指标", TopColor),
                ("渗水面指标", BottomColor)
            });
        }

        using var ms = new MemoryStream();
        bitmap.Save(ms, ImageFormat.Png);
        return ms.ToArray();
    }

    /// <summary>取一个等级：1–5 原样，0 / 越界 / 缺失一律按 1 级画（空记录照出）。</summary>
    private static int ResolveGrade(
        IReadOnlyDictionary<(string Surface, string Indicator), int>? grades,
        string surface, string indicator)
    {
        if (grades != null && grades.TryGetValue((surface, indicator), out int grade) && grade >= 1)
            return Math.Min(grade, MaxGrade);
        return 1;
    }

    /// <summary>图例右对齐排布：色块 18×18，项间留 22px，整体贴绘图区右上角。</summary>
    private static void DrawLegend(Graphics g, Font font, IReadOnlyList<(string Label, Color Color)> entries)
    {
        const float swatch = 18f;
        const float gap = 8f;
        const float between = 22f;

        var sizes = entries.Select(e => g.MeasureString(e.Label, font)).ToArray();
        float total = entries.Count * swatch + entries.Count * gap + sizes.Sum(s => s.Width)
                      + Math.Max(0, entries.Count - 1) * between;

        float x = Width - MarginRight - total;
        float top = 40f;

        for (int i = 0; i < entries.Count; i++)
        {
            using var brush = new SolidBrush(entries[i].Color);
            g.FillRectangle(brush, x, top, swatch, swatch);
            x += swatch + gap;
            g.DrawString(entries[i].Label, font, Brushes.Black, x, top - 2);
            x += sizes[i].Width + between;
        }
    }

    /// <summary>微软雅黑（Windows 自带，实验室系统必有）；构造失败回退通用无衬线，绝不因字体中断报告。</summary>
    private static Font CreateFont(float size, FontStyle style)
    {
        try { return new Font("Microsoft YaHei", size, style, GraphicsUnit.Pixel); }
        catch { return new Font(FontFamily.GenericSansSerif, size, style, GraphicsUnit.Pixel); }
    }
}
