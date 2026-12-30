using System.Globalization;
using NX_lims_Softlines_Command_System.src.Application.Contract.DTOs.YarnCountContext;
using NX_lims_Softlines_Command_System.src.Application.Interface.YarnCountContext;
using NX_lims_Softlines_Command_System.src.Application.Service.YarnCountContext;
using NX_lims_Softlines_Command_System.src.Domain.Share.DependencyInject;

namespace NX_lims_Softlines_Command_System.src.Infrastructure.ReportStorage;

/// <summary>
/// 纱支报告文件存储实现。
/// 范围 = SaveDocx 根目录 + 全部 YarnCount* 月度目录，只认 *_PHY_YarnCount.docx。
/// </summary>
public class YarnCountReportFileStore : IYarnCountReportFileStore, IScopedDependency
{
    /// <summary>报告文件名后缀 —— 只认这个后缀的 docx</summary>
    private const string ReportSuffix = "_PHY_YarnCount.docx";

    /// <summary>月度目录前缀，与 YarnCountReportService.MonthlyFolder() 一致</summary>
    private const string MonthFolderPrefix = "YarnCount";

    private readonly IWebHostEnvironment _env;

    public YarnCountReportFileStore(IWebHostEnvironment env)
    {
        _env = env;
    }

    /// <summary>报告根目录（wwwroot/DocxModel/SaveDocx）</summary>
    private string SaveDocxDir => Path.Combine(_env.WebRootPath, "DocxModel", "SaveDocx");

    public List<YarnCountReportFileMeta> ListReports(string? keyword)
    {
        string root = SaveDocxDir;
        if (!Directory.Exists(root))
            return new List<YarnCountReportFileMeta>();

        string? kw = string.IsNullOrWhiteSpace(keyword) ? null : keyword.Trim();
        var result = new List<YarnCountReportFileMeta>();

        foreach (string dir in EnumerateReportDirs(root))
        {
            foreach (string file in Directory.EnumerateFiles(dir, "*.docx", SearchOption.TopDirectoryOnly))
            {
                if (!TryParseMeta(file, out var meta)) continue;
                if (kw != null && !meta.ReportNumber.Contains(kw, StringComparison.OrdinalIgnoreCase)) continue;
                result.Add(meta);
            }
        }

        return result.OrderByDescending(m => m.GeneratedAt).ToList();
    }

    public string? ResolvePath(string fileName)
    {
        if (!IsYarnCountReportFileName(fileName))
            return null;

        string root = SaveDocxDir;

        // 当月目录 → 根目录（老报告）→ 其他月份目录
        string monthly = Path.Combine(root, YarnCountReportService.MonthlyFolder(), fileName);
        if (File.Exists(monthly)) return monthly;

        string legacy = Path.Combine(root, fileName);
        if (File.Exists(legacy)) return legacy;

        if (!Directory.Exists(root))
            return null;

        foreach (string dir in Directory.EnumerateDirectories(root, MonthFolderPrefix + "*", SearchOption.TopDirectoryOnly))
        {
            string candidate = Path.Combine(dir, fileName);
            if (File.Exists(candidate)) return candidate;
        }

        return null;
    }

    public bool DeleteReport(string fileName)
    {
        string? path = ResolvePath(fileName);
        if (path == null || !path.EndsWith(".docx", StringComparison.OrdinalIgnoreCase))
            return false;

        File.Delete(path);
        return true;
    }

    private static IEnumerable<string> EnumerateReportDirs(string root)
    {
        yield return root;

        foreach (string dir in Directory.EnumerateDirectories(root, MonthFolderPrefix + "*", SearchOption.TopDirectoryOnly))
            yield return dir;
    }

    private static bool IsYarnCountReportFileName(string? fileName)
        => !string.IsNullOrWhiteSpace(fileName)
           && Path.GetFileName(fileName) == fileName
           && fileName.EndsWith(ReportSuffix, StringComparison.OrdinalIgnoreCase);

    private static bool TryParseMeta(string fullPath, out YarnCountReportFileMeta meta)
    {
        meta = new YarnCountReportFileMeta();
        try
        {
            string fileName = Path.GetFileName(fullPath);
            if (!IsYarnCountReportFileName(fileName))
                return false;

            string name = fileName[..^ReportSuffix.Length];
            string[] parts = name.Split('_');
            if (parts.Length < 2)
                return false;

            meta.FileName = fileName;
            meta.ReportNumber = string.Join('_', parts[..^1]);
            meta.GeneratedAt = DateTime.TryParseExact(parts[^1], "yyMMddHHmmss", CultureInfo.InvariantCulture,
                    DateTimeStyles.None, out DateTime generated)
                ? generated
                : File.GetLastWriteTime(fullPath);
            meta.SizeBytes = new FileInfo(fullPath).Length;
            return true;
        }
        catch
        {
            return false;
        }
    }
}
