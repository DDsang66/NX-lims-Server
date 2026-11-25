using NX_lims_Softlines_Command_System.src.Domain.Aggregeates.MmtContext.Enums;
using NX_lims_Softlines_Command_System.src.Domain.Aggregeates.MmtContext.ValueObj;
using NX_lims_Softlines_Command_System.src.Domain.Share;

namespace NX_lims_Softlines_Command_System.src.Domain.Aggregeates.MmtContext;

/// <summary>
/// MMT 一次测试（聚合根）：记录头 + 试样明细。
/// 曲线点数据量太大（单次测试可达数千行），不作为子实体装进聚合，走独立批量写入/查询。
/// 统计行与评级不落库，读时现算。
/// </summary>
public sealed class MmtTest : AggregateRoot<MmtTestId, Guid>
{
    public string RecordName { get; private set; } = null!;

    public DateTime TestDate { get; private set; }

    public string? StandardNo { get; private set; }

    public string? Material { get; private set; }

    public string? SampleNo { get; private set; }

    public string? SampleName { get; private set; }

    public decimal? SpecimenRadiusMm { get; private set; }

    public string? EquipmentModel { get; private set; }

    public double? Temperature { get; private set; }

    public double? Humidity { get; private set; }

    public string? Operator { get; private set; }

    /// <summary>每组试样数（原 Ttimes，仅记录头保留；统计行按全部试样算）</summary>
    public int SpecimenCount { get; private set; }

    /// <summary>本次测试的浸水面修正系数快照</summary>
    public double TopCoefficient { get; private set; }

    /// <summary>本次测试的渗水面修正系数快照</summary>
    public double BottomCoefficient { get; private set; }

    /// <summary>computed / legacy_tabulated</summary>
    public string MetricsSource { get; private set; } = MmtMetricsSource.Computed;

    /// <summary>new / legacy</summary>
    public string SourceSystem { get; private set; } = MmtSourceSystem.New;

    public int? LegacySid { get; private set; }

    public DateTime CreatedAt { get; private set; }

    public string? CreatedBy { get; private set; }

    private readonly List<MmtSpecimen> _specimens = new();

    public IReadOnlyCollection<MmtSpecimen> Specimens => _specimens.AsReadOnly();

    private MmtTest() { }

    /// <summary>新建（本次测试）。</summary>
    public static MmtTest Create(
        MmtTestId id,
        string recordName,
        DateTime testDate,
        string? standardNo,
        string? material,
        string? sampleNo,
        string? sampleName,
        decimal? specimenRadiusMm,
        string? equipmentModel,
        double? temperature,
        double? humidity,
        string? operatorName,
        int specimenCount,
        double topCoefficient,
        double bottomCoefficient,
        string? metricsSource,
        string? sourceSystem,
        int? legacySid,
        string? createdBy,
        IReadOnlyList<MmtSpecimen> specimens)
        => Build(id, recordName, testDate, standardNo, material, sampleNo, sampleName,
            specimenRadiusMm, equipmentModel, temperature, humidity,
            operatorName, specimenCount, topCoefficient, bottomCoefficient, metricsSource, sourceSystem,
            legacySid, DateTime.UtcNow, createdBy, specimens);

    /// <summary>从数据库重建。</summary>
    public static MmtTest Reconstitute(
        MmtTestId id,
        string recordName,
        DateTime testDate,
        string? standardNo,
        string? material,
        string? sampleNo,
        string? sampleName,
        decimal? specimenRadiusMm,
        string? equipmentModel,
        double? temperature,
        double? humidity,
        string? operatorName,
        int specimenCount,
        double topCoefficient,
        double bottomCoefficient,
        string? metricsSource,
        string? sourceSystem,
        int? legacySid,
        DateTime createdAt,
        string? createdBy,
        IReadOnlyList<MmtSpecimen> specimens)
        => Build(id, recordName, testDate, standardNo, material, sampleNo, sampleName,
            specimenRadiusMm, equipmentModel, temperature, humidity,
            operatorName, specimenCount, topCoefficient, bottomCoefficient, metricsSource, sourceSystem,
            legacySid, createdAt, createdBy, specimens);

    private static MmtTest Build(
        MmtTestId id,
        string recordName,
        DateTime testDate,
        string? standardNo,
        string? material,
        string? sampleNo,
        string? sampleName,
        decimal? specimenRadiusMm,
        string? equipmentModel,
        double? temperature,
        double? humidity,
        string? operatorName,
        int specimenCount,
        double topCoefficient,
        double bottomCoefficient,
        string? metricsSource,
        string? sourceSystem,
        int? legacySid,
        DateTime createdAt,
        string? createdBy,
        IReadOnlyList<MmtSpecimen> specimens)
    {
        if (id == null) throw new ArgumentNullException(nameof(id));
        if (string.IsNullOrWhiteSpace(recordName))
            throw new ArgumentException("记录名不能为空", nameof(recordName));

        var test = new MmtTest
        {
            Id = id,
            RecordName = recordName,
            TestDate = testDate,
            StandardNo = standardNo,
            Material = material,
            SampleNo = sampleNo,
            SampleName = sampleName,
            SpecimenRadiusMm = specimenRadiusMm,
            EquipmentModel = equipmentModel,
            Temperature = temperature,
            Humidity = humidity,
            Operator = operatorName,
            SpecimenCount = specimenCount,
            TopCoefficient = topCoefficient,
            BottomCoefficient = bottomCoefficient,
            MetricsSource = string.IsNullOrWhiteSpace(metricsSource) ? MmtMetricsSource.Computed : metricsSource,
            SourceSystem = string.IsNullOrWhiteSpace(sourceSystem) ? MmtSourceSystem.New : sourceSystem,
            LegacySid = legacySid,
            CreatedAt = createdAt,
            CreatedBy = createdBy
        };

        if (specimens != null)
            test._specimens.AddRange(specimens);

        return test;
    }
}

/// <summary>指标来源：正常曲线算出 / 历史无曲线记录只搬原表指标。</summary>
public static class MmtMetricsSource
{
    public const string Computed = "computed";

    public const string LegacyTabulated = "legacy_tabulated";
}

/// <summary>数据来源系统。</summary>
public static class MmtSourceSystem
{
    public const string New = "new";

    public const string Legacy = "legacy";
}
