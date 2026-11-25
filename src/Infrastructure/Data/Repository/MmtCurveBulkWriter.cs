// ============================================================
// MMT 曲线点批量写入 (MmtCurveBulkWriter)
//
// 为什么不用 EF: 单条记录 2–3 万点、历史导入 166 万点, 逐行 Add 会
// 让跟踪器和 SaveChanges 都爆掉。这里直接 SqlBulkCopy, 目标表
// dbo.mmt_curve_point（复合聚簇主键, 无 identity）。
//
// 关键约定:
//   - 必须跑在调用方已开启的 EF 事务里（取 CurrentTransaction 的
//     SqlTransaction 交给 SqlBulkCopy）, 否则记录头回滚而曲线残留;
//   - 目标列按 DataTable 的列名显式映射, 不依赖列序号;
//   - 每 BatchSize 行写一次, 避免大记录内存峰值。
// ============================================================
using System.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using NX_lims_Softlines_Command_System.src.Domain.Contract.Repository.MmtContext;
using NX_lims_Softlines_Command_System.src.Domain.Share.DependencyInject;
using NX_lims_Softlines_Command_System.src.Infrastructure.Data.Persistence;

namespace NX_lims_Softlines_Command_System.src.Infrastructure.Data.Repository;

/// <summary>曲线点 SqlBulkCopy 写入器。</summary>
public class MmtCurveBulkWriter : IMmtCurveBulkWriter, IScopedDependency
{
    private const string DestinationTable = "dbo.mmt_curve_point";
    private const int BatchSize = 10_000;

    private static readonly string[] Columns =
    {
        "test_id", "specimen_no", "surface", "point_index",
        "time_sec", "r1", "r2", "r3", "r4", "r5", "r6", "radius"
    };

    private readonly dbContext _context;

    public MmtCurveBulkWriter(dbContext context) { _context = context; }

    public async Task<int> WriteAsync(Guid testId, IReadOnlyList<MmtCurveSeries> series, CancellationToken ct)
    {
        if (testId == Guid.Empty)
            throw new ArgumentException("testId 不能为空", nameof(testId));
        if (series == null || series.Count == 0)
            return 0;

        var connection = (SqlConnection)_context.Database.GetDbConnection();
        var sqlTransaction = (SqlTransaction?)_context.Database.CurrentTransaction?.GetDbTransaction();

        var openedHere = connection.State != ConnectionState.Open;
        if (openedHere)
            await connection.OpenAsync(ct);

        var written = 0;

        try
        {
            using var bulk = new SqlBulkCopy(connection, SqlBulkCopyOptions.Default, sqlTransaction)
            {
                DestinationTableName = DestinationTable,
                BatchSize = BatchSize,
                BulkCopyTimeout = 600
            };

            foreach (var column in Columns)
                bulk.ColumnMappings.Add(column, column);

            var table = CreateTable();

            foreach (var curve in series)
            {
                for (var i = 0; i < curve.Samples.Count; i++)
                {
                    var sample = curve.Samples[i];
                    table.Rows.Add(
                        testId,
                        curve.SpecimenNo,
                        (byte)curve.Surface,
                        i,
                        sample.TimeSec,
                        sample.R1, sample.R2, sample.R3, sample.R4, sample.R5, sample.R6,
                        sample.Radius);

                    if (table.Rows.Count >= BatchSize)
                    {
                        await bulk.WriteToServerAsync(table, ct);
                        written += table.Rows.Count;
                        table.Rows.Clear();
                    }
                }
            }

            if (table.Rows.Count > 0)
            {
                await bulk.WriteToServerAsync(table, ct);
                written += table.Rows.Count;
                table.Rows.Clear();
            }
        }
        finally
        {
            if (openedHere)
                await connection.CloseAsync();
        }

        return written;
    }

    private static DataTable CreateTable()
    {
        var table = new DataTable();
        table.Columns.Add("test_id", typeof(Guid));
        table.Columns.Add("specimen_no", typeof(int));
        table.Columns.Add("surface", typeof(byte));
        table.Columns.Add("point_index", typeof(int));
        table.Columns.Add("time_sec", typeof(double));
        table.Columns.Add("r1", typeof(double));
        table.Columns.Add("r2", typeof(double));
        table.Columns.Add("r3", typeof(double));
        table.Columns.Add("r4", typeof(double));
        table.Columns.Add("r5", typeof(double));
        table.Columns.Add("r6", typeof(double));
        table.Columns.Add("radius", typeof(double));
        return table;
    }
}
