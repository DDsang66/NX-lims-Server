using System.Text.RegularExpressions;
using NX_lims_Softlines_Command_System.src.Application.Interface.StandardPdfContext;
using NX_lims_Softlines_Command_System.src.Domain.Share.DependencyInject;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;

namespace NX_lims_Softlines_Command_System.src.Application.Service.StandardPdfContext;

/// <summary>
/// 基于 PDF 文字层坐标的条款号识别器。
/// 规则：只看靠左条款列，跳过页眉页脚，排除尺寸/年份等数值，按层级顺序校验并去重。
/// </summary>
public class PdfClauseExtractor : IPdfClauseExtractor, IScopedDependency
{
    private static readonly Regex PureNumberRegex = new(@"^\d+(?:\.\d+)*$", RegexOptions.Compiled);
    private static readonly Regex ChineseTopRegex = new(@"^(\d{1,2})\s*[、．]\s*(.+)$", RegexOptions.Compiled);
    private static readonly Regex NumberWithTitleRegex = new(@"^(\d+(?:\.\d+)*)\s+(.+)$", RegexOptions.Compiled);
    private static readonly Regex AnnexRegex = new(@"^(附录|Annex)\s*([A-Z])(?:\s|[\.．:：].*)?$", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    public List<ExtractedPdfClause> Extract(string physicalPath)
    {
        var result = new List<ExtractedPdfClause>();
        if (string.IsNullOrWhiteSpace(physicalPath) || !File.Exists(physicalPath))
            return result;

        var candidates = new List<(string ClauseNo, string? Title, int PageNo, int Level)>();

        using var document = PdfDocument.Open(physicalPath);
        foreach (var page in document.GetPages())
            CollectPageCandidates(page, candidates);

        ValidateAndDedupe(candidates, result);
        return result;
    }

    private static void CollectPageCandidates(
        Page page,
        List<(string ClauseNo, string? Title, int PageNo, int Level)> candidates)
    {
        var width = page.Width;
        var height = page.Height;
        if (width <= 0 || height <= 0)
            return;

        var lines = BuildLines(page.GetWords());

        // 去掉页眉/页脚后的行，用于计算当前页面左侧起点
        var contentLines = lines.Where(l =>
            !string.IsNullOrWhiteSpace(l.Text)
            && l.Bottom < height * 0.94
            && l.Bottom > height * 0.06).ToList();

        if (contentLines.Count == 0)
            return;

        var pageMinLeft = contentLines.Min(l => l.Left);
        var leftThreshold = pageMinLeft + Math.Max(10, width * 0.015);

        for (var i = 0; i < contentLines.Count; i++)
        {
            var line = contentLines[i];
            if (line.Left > leftThreshold)
                continue;

            var text = NormalizeLineText(line.Text);
            if (string.IsNullOrWhiteSpace(text))
                continue;

            if (TryParseClause(text, out var clauseNo, out var title, out var level))
            {
                // 纯条款号行：尝试取下一行作为标题（只接受贴近缩进的下一行）
                if (string.IsNullOrEmpty(title) && i + 1 < contentLines.Count)
                {
                    var next = contentLines[i + 1];
                    var nextText = NormalizeLineText(next.Text);
                    if (!string.IsNullOrWhiteSpace(nextText)
                        && !TryParseClause(nextText, out _, out _, out _)
                        && next.Left - line.Left <= 35)
                    {
                        title = nextText.Length > 200 ? nextText[..200] : nextText;
                    }
                }

                candidates.Add((clauseNo, string.IsNullOrWhiteSpace(title) ? null : title, page.Number, level));
                continue;
            }

            var annex = AnnexRegex.Match(text);
            if (annex.Success)
            {
                var no = annex.Groups[1].Value.Equals("Annex", StringComparison.OrdinalIgnoreCase)
                    ? $"Annex {annex.Groups[2].Value}"
                    : $"附录{annex.Groups[2].Value}";
                candidates.Add((no, null, page.Number, 1));
            }
        }
    }

    private static List<PdfLine> BuildLines(IEnumerable<Word> words)
    {
        var items = words
            .Where(w => !string.IsNullOrWhiteSpace(w.Text) && w.Letters.Count > 0)
            .Select(w =>
            {
                var baseline = w.Letters[0].StartBaseLine.Y;
                return new WordItem(w.Text, w.BoundingBox.Left, w.BoundingBox.Right, baseline);
            })
            .OrderByDescending(w => w.Y)
            .ThenBy(w => w.X)
            .ToList();

        // 先按基线聚成行，再按较大的水平间隙拆成段，避免把表格的条款列和正文列拼在一起
        var rawLines = new List<PdfLine>();
        foreach (var item in items)
        {
            var line = rawLines.LastOrDefault(l => Math.Abs(l.Y - item.Y) <= 2.5);
            if (line == null)
            {
                rawLines.Add(new PdfLine(item.Y, item.X, new List<WordItem> { item }));
            }
            else
            {
                line.Words.Add(item);
                if (item.X < line.Left) line.Left = item.X;
            }
        }

        var lines = new List<PdfLine>();
        foreach (var raw in rawLines)
        {
            raw.Words.Sort((a, b) => a.X.CompareTo(b.X));
            var current = new List<WordItem>();
            double? lastRight = null;

            foreach (var word in raw.Words)
            {
                if (lastRight.HasValue && word.X - lastRight.Value > 12)
                {
                    lines.Add(MakeLine(raw.Y, current));
                    current = new List<WordItem>();
                }

                current.Add(word);
                lastRight = word.Right;
            }

            if (current.Count > 0)
                lines.Add(MakeLine(raw.Y, current));
        }

        return lines.OrderByDescending(l => l.Y).ToList();
    }

    private static PdfLine MakeLine(double y, List<WordItem> words)
    {
        var line = new PdfLine(y, words.Min(w => w.X), words);
        line.Text = string.Join(" ", words.Select(w => w.Text));
        return line;
    }

    private static string NormalizeLineText(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return string.Empty;
        return Regex.Replace(text.Trim(), @"\s+", " ");
    }

    private static bool TryParseClause(string text, out string clauseNo, out string title, out int level)
    {
        clauseNo = string.Empty;
        title = string.Empty;
        level = 0;

        var cleaned = text.Trim();

        if (PureNumberRegex.IsMatch(cleaned))
        {
            clauseNo = cleaned;
            level = cleaned.Count(ch => ch == '.') + 1;
            return true;
        }

        var chinese = ChineseTopRegex.Match(cleaned);
        if (chinese.Success)
        {
            clauseNo = chinese.Groups[1].Value;
            title = chinese.Groups[2].Value.Trim();
            level = 1;
            return true;
        }

        var numbered = NumberWithTitleRegex.Match(cleaned);
        if (numbered.Success)
        {
            var no = numbered.Groups[1].Value;
            var rest = numbered.Groups[2].Value.Trim();

            // 避免把 "7.5 cm" / "7 岁" 这类数值当条款号
            if (Regex.IsMatch(rest, @"^(cm|mm|m|kg|g|%|岁|年|月|天|小时|分钟|秒)(\b|\s|$)", RegexOptions.IgnoreCase))
                return false;

            clauseNo = no;
            title = rest;
            level = no.Count(ch => ch == '.') + 1;
            return true;
        }

        return false;
    }

    private static void ValidateAndDedupe(
        List<(string ClauseNo, string? Title, int PageNo, int Level)> candidates,
        List<ExtractedPdfClause> result)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var lastMajor = 0;

        foreach (var c in candidates)
        {
            if (string.IsNullOrWhiteSpace(c.ClauseNo) || !seen.Add(c.ClauseNo))
                continue;

            if (c.ClauseNo.StartsWith("附录", StringComparison.OrdinalIgnoreCase)
                || c.ClauseNo.StartsWith("Annex", StringComparison.OrdinalIgnoreCase))
            {
                result.Add(new ExtractedPdfClause(c.ClauseNo, c.Title, c.PageNo, 1));
                continue;
            }

            var parts = c.ClauseNo.Split('.').Select(p => int.TryParse(p, out var v) ? v : -1).ToArray();
            if (parts.Any(p => p < 0))
            {
                seen.Remove(c.ClauseNo);
                continue;
            }

            var major = parts[0];
            if (parts.Length == 1)
            {
                if (major < 1 || major > 30 || major < lastMajor || major == lastMajor)
                {
                    seen.Remove(c.ClauseNo);
                    continue;
                }

                lastMajor = major;
                result.Add(new ExtractedPdfClause(c.ClauseNo, c.Title, c.PageNo, 1));
                continue;
            }

            // 子条款校验：不得跳到完全未知的大章节；新章节一般从 X.1 开始。
            // 同一大章节内允许缺号（PDF 中个别条款可能漏识别），避免后面的条款被连带丢弃。
            if (major > lastMajor)
            {
                if (major > 30 || parts[1] != 1)
                {
                    seen.Remove(c.ClauseNo);
                    continue;
                }
                lastMajor = major;
            }
            else if (major < lastMajor)
            {
                seen.Remove(c.ClauseNo);
                continue;
            }

            if (parts.Any(p => p < 1))
            {
                seen.Remove(c.ClauseNo);
                continue;
            }

            result.Add(new ExtractedPdfClause(c.ClauseNo, c.Title, c.PageNo, parts.Length));
        }
    }

    private sealed class WordItem
    {
        public WordItem(string text, double x, double right, double y)
        {
            Text = text;
            X = x;
            Right = right;
            Y = y;
        }
        public string Text { get; }
        public double X { get; }
        public double Right { get; }
        public double Y { get; }
    }

    private sealed class PdfLine
    {
        public PdfLine(double y, double left, List<WordItem> words)
        {
            Y = y;
            Left = left;
            Words = words;
        }
        public double Y { get; }
        public double Left { get; set; }
        public double Bottom => Y; // PDF 坐标里基线 Y 越大越靠上，使用同一值做页面上下过滤
        public List<WordItem> Words { get; }
        public string Text { get; set; } = string.Empty;
    }
}
