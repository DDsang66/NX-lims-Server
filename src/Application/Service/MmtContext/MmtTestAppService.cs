using NX_lims_Softlines_Command_System.src.Application.Contract.DTOs.MmtContext;
using NX_lims_Softlines_Command_System.src.Application.Interface.MmtContext;
using NX_lims_Softlines_Command_System.src.Domain.Aggregeates.MmtContext;
using NX_lims_Softlines_Command_System.src.Domain.Aggregeates.MmtContext.Enums;
using NX_lims_Softlines_Command_System.src.Domain.Aggregeates.MmtContext.ValueObj;
using NX_lims_Softlines_Command_System.src.Domain.Contract.Repository.MmtContext;
using NX_lims_Softlines_Command_System.src.Domain.Contract.Util;
using NX_lims_Softlines_Command_System.src.Domain.Share;
using NX_lims_Softlines_Command_System.src.Domain.Share.DependencyInject;
using NX_lims_Softlines_Command_System.src.Domain.Share.Interface;

namespace NX_lims_Softlines_Command_System.src.Application.Service.MmtContext;

/// <summary>
/// MMT 测试记录应用服务。
///
/// 口径:
///   - 指标一律由后端从原始曲线算（POST /records 不信任客户端传来的指标）；
///   - 保存 = 头 + 试样（普通 EF 提交）+ 曲线（SqlBulkCopy）, 同一事务, 失败整体回滚；
///   - 统计行与评级不落库, 详情里现算。
/// </summary>
public class MmtTestAppService : IMmtTestAppService, IScopedDependency
{
    private readonly IMmtTestRepository _repo;
    private readonly IMmtCurveBulkWriter _bulkWriter;
    private readonly IMmtCurveQuery _curveQuery;
    private readonly IMmtCalibrationConfigRepository _configRepo;
    private readonly IUnitOfWork _unitOfWork;

    public MmtTestAppService(
        IMmtTestRepository repo,
        IMmtCurveBulkWriter bulkWriter,
        IMmtCurveQuery curveQuery,
        IMmtCalibrationConfigRepository configRepo,
        IUnitOfWork unitOfWork)
    {
        _repo = repo;
        _bulkWriter = bulkWriter;
        _curveQuery = curveQuery;
        _configRepo = configRepo;
        _unitOfWork = unitOfWork;
    }

    // ============ 计算（不落库） ============

    public async Task<Result<MmtComputeResultDto>> ComputeAsync(MmtComputeRequestDto dto, CancellationToken ct)
    {
        if (dto == null)
            return Result<MmtComputeResultDto>.Fail("请求不能为空");
        if (dto.Specimens == null || dto.Specimens.Count == 0)
            return Result<MmtComputeResultDto>.Fail("试样列表为空");

        var (top, bottom, error) = await ResolveCoefficientsAsync(dto.TopCoefficient, dto.BottomCoefficient, ct);
        if (error != null)
            return Result<MmtComputeResultDto>.Fail(error);

        var result = new MmtComputeResultDto { TopCoefficient = top, BottomCoefficient = bottom };
        foreach (var specimen in dto.Specimens.OrderBy(s => s.SpecimenNo))
        {
            result.Specimens.Add(new MmtComputedSpecimenDto
            {
                SpecimenNo = specimen.SpecimenNo,
                Metrics = ToDto(MmtCalculationService.Calculate(
                    ToSamples(specimen.Top), ToSamples(specimen.Bottom), top, bottom))
            });
        }

        return Result<MmtComputeResultDto>.Ok(result);
    }

    // ============ 保存 ============

    public async Task<Result<MmtRecordDetailDto>> SaveAsync(MmtSaveRecordRequestDto dto, CancellationToken ct)
    {
        if (dto == null)
            return Result<MmtRecordDetailDto>.Fail("请求不能为空");
        if (string.IsNullOrWhiteSpace(dto.RecordName))
            return Result<MmtRecordDetailDto>.Fail("记录名不能为空");
        if (dto.Specimens == null || dto.Specimens.Count == 0)
            return Result<MmtRecordDetailDto>.Fail("试样列表为空");
        if (dto.Specimens.Any(s => s.SpecimenNo <= 0))
            return Result<MmtRecordDetailDto>.Fail("试样号必须从 1 开始");
        if (dto.Specimens.Select(s => s.SpecimenNo).Distinct().Count() != dto.Specimens.Count)
            return Result<MmtRecordDetailDto>.Fail("试样号重复");

        var (top, bottom, error) = await ResolveCoefficientsAsync(dto.TopCoefficient, dto.BottomCoefficient, ct);
        if (error != null)
            return Result<MmtRecordDetailDto>.Fail(error);

        var ordered = dto.Specimens.OrderBy(s => s.SpecimenNo).ToList();

        // 记录头的「每组试样数」（原 Ttimes）：没传时按试样总数
        var specimenCount = dto.SpecimenCount > 0 ? dto.SpecimenCount : ordered.Count;
        var now = DateTime.UtcNow;

        var specimens = ordered
            .Select(s => MmtSpecimen.Create(
                s.SpecimenNo,
                MmtCalculationService.Calculate(
                    ToSamples(s.Top), ToSamples(s.Bottom), top, bottom),
                now))
            .ToList();

        var test = MmtTest.Create(
            MmtTestId.New(),
            dto.RecordName.Trim(),
            dto.TestDate ?? DateTime.Today,
            dto.StandardNo,
            dto.Material,
            dto.SampleNo,
            dto.SampleName,
            dto.SpecimenRadiusMm,
            dto.EquipmentModel,
            dto.Temperature,
            dto.Humidity,
            dto.Operator,
            specimenCount,
            top,
            bottom,
            MmtMetricsSource.Computed,
            MmtSourceSystem.New,
            legacySid: null,
            dto.CreatedBy,
            specimens);

        var series = BuildSeries(ordered);

        await using var tx = await _unitOfWork.BeginTransactionAsync(ct);
        try
        {
            await _repo.AddAsync(test, ct);
            await _unitOfWork.SaveChangesAsync(ct);

            if (series.Sum(s => s.Samples.Count) > 0)
                await _bulkWriter.WriteAsync(test.Id.Value, series, ct);

            await _unitOfWork.CommitTransactionAsync(ct);
        }
        catch
        {
            await _unitOfWork.RollbackTransactionAsync();
            throw;
        }

        return await GetDetailAsync(test.Id.Value, ct);
    }

    // ============ 查询 ============

    public async Task<Result<PagedResult<MmtRecordListItemDto>>> GetPagedAsync(
        string? keyword, int pageNum, int pageSize, CancellationToken ct)
    {
        var (items, total) = await _repo.GetPagedAsync(keyword, pageNum, pageSize, ct);

        return Result<PagedResult<MmtRecordListItemDto>>.Ok(
            new PagedResult<MmtRecordListItemDto>(items.Select(ToListItem).ToList(), total));
    }

    public async Task<Result<MmtRecordDetailDto>> GetDetailAsync(Guid id, CancellationToken ct)
    {
        if (id == Guid.Empty)
            return Result<MmtRecordDetailDto>.Fail("记录 Id 不能为空");

        var test = await _repo.GetByIdAsync(new MmtTestId(id), ct);
        return test == null
            ? Result<MmtRecordDetailDto>.Fail("记录不存在")
            : Result<MmtRecordDetailDto>.Ok(BuildDetail(test));
    }

    public async Task<Result<List<MmtCurveDto>>> GetCurveAsync(
        Guid id, int? specimenNo, int? maxPoints, CancellationToken ct)
    {
        if (id == Guid.Empty)
            return Result<List<MmtCurveDto>>.Fail("记录 Id 不能为空");

        var test = await _repo.GetByIdAsync(new MmtTestId(id), ct);
        if (test == null)
            return Result<List<MmtCurveDto>>.Fail("记录不存在");

        var columns = await _curveQuery.GetByTestAsync(id, specimenNo, maxPoints, ct);

        return Result<List<MmtCurveDto>>.Ok(columns.Select(c => new MmtCurveDto
        {
            SpecimenNo = c.SpecimenNo,
            Surface = SurfaceName(c.Surface),
            TimeSec = c.TimeSec,
            R1 = c.R1,
            R2 = c.R2,
            R3 = c.R3,
            R4 = c.R4,
            R5 = c.R5,
            R6 = c.R6,
            Radius = c.Radius
        }).ToList());
    }

    // ============ 删除 ============

    public async Task<Result> DeleteAsync(Guid id, CancellationToken ct)
    {
        if (id == Guid.Empty)
            return Result.Fail("记录 Id 不能为空");

        await using var tx = await _unitOfWork.BeginTransactionAsync(ct);
        try
        {
            var deleted = await _repo.DeleteAsync(new MmtTestId(id), ct);
            if (!deleted)
            {
                await _unitOfWork.RollbackTransactionAsync();
                return Result.Fail("记录不存在");
            }

            await _unitOfWork.CommitTransactionAsync(ct);
            return Result.Ok();
        }
        catch
        {
            await _unitOfWork.RollbackTransactionAsync();
            throw;
        }
    }

    // ============ 内部 ============

    /// <summary>系数：请求里给了就用请求的（允许只改一侧），否则取当前配置。</summary>
    private async Task<(double Top, double Bottom, string? Error)> ResolveCoefficientsAsync(
        double? top, double? bottom, CancellationToken ct)
    {
        if (top is <= 0)
            return (0, 0, "浸水面修正系数必须大于 0");
        if (bottom is <= 0)
            return (0, 0, "渗水面修正系数必须大于 0");

        if (top.HasValue && bottom.HasValue)
            return (top.Value, bottom.Value, null);

        var config = await _configRepo.GetAsync(ct);
        if (config == null)
            return (0, 0, "未找到 MMT 修正系数配置，请先执行 Scripts/CreateMmtContext.sql 初始化");

        return (top ?? config.TopCoefficient, bottom ?? config.BottomCoefficient, null);
    }

    private static List<MmtCurveSeries> BuildSeries(IReadOnlyList<MmtCurveInputSpecimenDto> specimens)
    {
        var series = new List<MmtCurveSeries>(specimens.Count * 2);
        foreach (var specimen in specimens)
        {
            series.Add(new MmtCurveSeries(specimen.SpecimenNo, MmtSurface.Top, ToSamples(specimen.Top)));
            series.Add(new MmtCurveSeries(specimen.SpecimenNo, MmtSurface.Bottom, ToSamples(specimen.Bottom)));
        }

        return series;
    }

    /// <summary>入参点位 → 曲线点（半径档位按原软件规则由 6 路环推得）。</summary>
    private static List<MmtCurveSample> ToSamples(List<MmtCurveInputPointDto>? points)
    {
        if (points == null || points.Count == 0)
            return new List<MmtCurveSample>();

        var samples = new List<MmtCurveSample>(points.Count);
        foreach (var p in points)
        {
            samples.Add(new MmtCurveSample(
                p.TimeSec, p.R1, p.R2, p.R3, p.R4, p.R5, p.R6,
                MmtCalculationService.RadiusLevel(p.R1, p.R2, p.R3, p.R4, p.R5, p.R6)));
        }

        return samples;
    }

    internal static MmtRecordDetailDto BuildDetail(MmtTest test)
    {
        var ordered = test.Specimens.OrderBy(s => s.SpecimenNo).ToList();
        var metrics = ordered.Select(s => s.Metrics).ToList();

        // 统计行与评级共用同一份 2 位小数均值, 保证报告/详情上的数字与等级不会出现
        // 「印 3.00 却给 4 级」这种边界错位。
        var statistics = MmtStatisticsService.Calculate(metrics);
        var gradeBase = statistics.Count > 0 ? statistics[0].Average : MmtSpecimenMetrics.Zero;

        return new MmtRecordDetailDto
        {
            Id = test.Id.Value,
            RecordName = test.RecordName,
            TestDate = test.TestDate,
            StandardNo = test.StandardNo,
            Material = test.Material,
            SampleNo = test.SampleNo,
            SampleName = test.SampleName,
            SpecimenRadiusMm = test.SpecimenRadiusMm,
            EquipmentModel = test.EquipmentModel,
            Temperature = test.Temperature,
            Humidity = test.Humidity,
            Operator = test.Operator,
            SpecimenCount = test.SpecimenCount,
            TopCoefficient = test.TopCoefficient,
            BottomCoefficient = test.BottomCoefficient,
            MetricsSource = test.MetricsSource,
            SourceSystem = test.SourceSystem,
            LegacySid = test.LegacySid,
            CreatedAt = test.CreatedAt,
            CreatedBy = test.CreatedBy,
            Specimens = ordered.Select(s => new MmtSpecimenResultDto
            {
                SpecimenNo = s.SpecimenNo,
                Metrics = ToDto(s.Metrics)
            }).ToList(),
            Statistics = statistics
                .Select(b => new MmtStatisticsDto
                {
                    SampleCount = b.SampleCount,
                    Max = ToDto(b.Max),
                    Min = ToDto(b.Min),
                    Average = ToDto(b.Average),
                    Cv = ToDto(b.Cv)
                }).ToList(),
            Grades = MmtGradingService.Grade(
                    gradeBase,
                    MmtStandardResolver.FromStandardNo(test.StandardNo))
                .Select(g => new MmtGradeRowDto
                {
                    Surface = SurfaceName(g.Surface),
                    Indicator = IndicatorName(g.Indicator),
                    Grade = g.Grade
                }).ToList()
        };
    }

    private static MmtRecordListItemDto ToListItem(MmtTest test) => new()
    {
        Id = test.Id.Value,
        RecordName = test.RecordName,
        TestDate = test.TestDate,
        StandardNo = test.StandardNo,
        Material = test.Material,
        SampleNo = test.SampleNo,
        SampleName = test.SampleName,
        SpecimenCount = test.SpecimenCount,
        TopCoefficient = test.TopCoefficient,
        BottomCoefficient = test.BottomCoefficient,
        MetricsSource = test.MetricsSource,
        SourceSystem = test.SourceSystem,
        LegacySid = test.LegacySid,
        CreatedAt = test.CreatedAt
    };

    private static MmtMetricsDto ToDto(MmtSpecimenMetrics m) => new()
    {
        WtTop = m.WtTop,
        WtBottom = m.WtBottom,
        ArTop = m.ArTop,
        ArBottom = m.ArBottom,
        MwrTop = m.MwrTop,
        MwrBottom = m.MwrBottom,
        SsTop = m.SsTop,
        SsBottom = m.SsBottom,
        Aopi = m.Aopi,
        Ommc = m.Ommc
    };

    private static string SurfaceName(MmtSurface surface)
        => surface == MmtSurface.Bottom ? "bottom" : "top";

    private static string IndicatorName(MmtGradeIndicator indicator) => indicator switch
    {
        MmtGradeIndicator.WettingTime => "wettingTime",
        MmtGradeIndicator.AbsorptionRate => "absorptionRate",
        MmtGradeIndicator.MaxWettedRadius => "maxWettedRadius",
        MmtGradeIndicator.SpreadingSpeed => "spreadingSpeed",
        MmtGradeIndicator.OneWayTransport => "oneWayTransport",
        MmtGradeIndicator.OverallMoistureManagement => "overallMoistureManagement",
        _ => indicator.ToString()
    };
}
