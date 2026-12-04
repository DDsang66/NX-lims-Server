using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using NX_lims_Softlines_Command_System.src.Application.Contract.DTOs;
using NX_lims_Softlines_Command_System.src.Application.Contract.DTOs.MmtContext;
using NX_lims_Softlines_Command_System.src.Application.Interface;
using NX_lims_Softlines_Command_System.src.Application.Interface.MmtContext;
using NX_lims_Softlines_Command_System.src.Domain.Aggregeates.MmtContext.Enums;
using NX_lims_Softlines_Command_System.src.Domain.Share;
using NX_lims_Softlines_Command_System.src.Domain.Share.DependencyInject;

namespace NX_lims_Softlines_Command_System.src.Application.Service.MmtContext;

/// <summary>
/// MMT（AATCC 195）报告生成应用服务 — 编排。
/// 职责: 校验请求 → 从详情服务取权威数值/评级 → 组填充模型 → 复制模板 → 引擎就地填充 → 返回下载链接。
///
/// 依赖 IMmtTestAppService 而不是仓储: 统计与评级只有一份实现,
/// 详情页、图表、报告三处的等级必须同源（都来自 detail.Grades）, 这里不重算评级。
/// 表 1 的 As Received / After laundering 两组列填同一份全试样平均（2026-10-28 用户裁定）。
/// 空记录（legacy_tabulated）照出: 无试样 → 全 0、评级按 0 落级、柱状图全 1 级。
/// </summary>
public class MmtReportService : IMmtReportService, IScopedDependency
{
    /// <summary>报告模板（相对 wwwroot）—— 记录的标准号决定用哪一份, 两份正文表结构同构。</summary>
    private static readonly string AatccTemplateRelativePath =
        Path.Combine("DocxModel", "Common_PHY", "PHY_AATCC195.docx");

    private static readonly string GbTemplateRelativePath =
        Path.Combine("DocxModel", "Common_PHY", "PHY_GB21655.2.docx");

    /// <summary>报告文件 mode 段（文件名末段 _mmt.docx, 与干燥速率的 nf5022/aatcc201 区分）。</summary>
    private const string ReportMode = "mmt";

    /// <summary>五段式报告号, 与前端的 REPORT_NO_PATTERN 一致。</summary>
    // 末段可编辑（默认 .01），但必须是两位数字
    private static readonly Regex ReportNumberPattern =
        new(@"^87\.(405|441)\.\d{2}\.\d+\.\d{2}$", RegexOptions.Compiled);

    private readonly IMmtTestAppService _testService;
    private readonly IMmtDocxEngine _engine;
    private readonly IReportFileStore _reportStore;

    public MmtReportService(
        IMmtTestAppService testService,
        IMmtDocxEngine engine,
        IReportFileStore reportStore)
    {
        _testService = testService;
        _engine = engine;
        _reportStore = reportStore;
    }

    /// <inheritdoc />
    public async Task<Result<DocxUrlResponseDto>> GenerateAsync(MmtReportRequestDto dto, CancellationToken ct)
    {
        if (dto == null)
            return Result<DocxUrlResponseDto>.Fail("请求不能为空");
        if (dto.RecordId == Guid.Empty)
            return Result<DocxUrlResponseDto>.Fail("记录 Id 不能为空");
        if (string.IsNullOrWhiteSpace(dto.ReportNumber))
            return Result<DocxUrlResponseDto>.Fail("报告号不能为空");
        if (!ReportNumberPattern.IsMatch(dto.ReportNumber.Trim()))
            return Result<DocxUrlResponseDto>.Fail("报告号格式应为 87.405/441.年份.序号.01");

        // 记录不存在/查询失败 → 原样透传详情服务的错误
        var detailResult = await _testService.GetDetailAsync(dto.RecordId, ct);
        if (detailResult.IsFailure)
            return Result<DocxUrlResponseDto>.Fail(detailResult.Error);
        var detail = detailResult.Value!;

        // 全试样算术平均（入库值本身已 2 位小数, 这里再四舍五入一次以消掉浮点累加尾差）
        double Average(Func<MmtMetricsDto, double> pick)
        {
            if (detail.Specimens.Count == 0) return 0;
            double sum = detail.Specimens.Sum(s => pick(s.Metrics));
            return Math.Round(sum / detail.Specimens.Count, 2, MidpointRounding.ToEven);
        }

        // 12 行评级 → (surface, indicator) 查表; 理论上键唯一, 分组兜一层防止重复键抛异常
        var grades = detail.Grades
            .GroupBy(g => (g.Surface, g.Indicator))
            .ToDictionary(g => g.Key, g => g.First().Grade);

        // 柱状图渲染异常不阻塞报告: 失败置 null, 引擎见 null 不插图
        byte[]? chartPng;
        try { chartPng = MmtChartService.RenderGradeChart(grades); }
        catch { chartPng = null; }

        var model = new MmtReportFillModel
        {
            ReportNumber = dto.ReportNumber.Trim(),
            TestDateText = detail.TestDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            TemperatureText = detail.Temperature?.ToString("0.##", CultureInfo.InvariantCulture),
            HumidityText = detail.Humidity?.ToString("0.##", CultureInfo.InvariantCulture),
            SpecimenCount = detail.SpecimenCount,
            Material = detail.Material,
            SampleNo = detail.SampleNo,
            SpecimenRadiusMm = detail.SpecimenRadiusMm,
            WtTop = Average(m => m.WtTop),
            WtBottom = Average(m => m.WtBottom),
            ArTop = Average(m => m.ArTop),
            ArBottom = Average(m => m.ArBottom),
            MwrTop = Average(m => m.MwrTop),
            MwrBottom = Average(m => m.MwrBottom),
            SsTop = Average(m => m.SsTop),
            SsBottom = Average(m => m.SsBottom),
            Aopi = Average(m => m.Aopi),
            Ommc = Average(m => m.Ommc),
            Grades = grades,
            ChartPng = chartPng
        };

        try
        {
            // 模板缺失/引擎结构校验失败都抛异常 → 统一转 Fail
            string templatePath = MmtStandardResolver.FromStandardNo(detail.StandardNo) == MmtStandard.Gb21655_2
                ? GbTemplateRelativePath
                : AatccTemplateRelativePath;
            string targetPath = _reportStore.PrepareReportFile(
                templatePath, model.ReportNumber, ReportMode);
            _engine.FillReport(targetPath, model);

            string fileName = Path.GetFileName(targetPath);
            return Result<DocxUrlResponseDto>.Ok(new DocxUrlResponseDto
            {
                fileKey = fileName,
                fileName = fileName,
                downloadUrl = $"/api/Mmt/reports/{fileName}"
            });
        }
        catch (Exception ex)
        {
            return Result<DocxUrlResponseDto>.Fail("生成报告失败: " + ex.Message);
        }
    }
}
