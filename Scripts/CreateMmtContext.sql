-- ============================================================
-- MMT（液态水分管理仪 DR290MMT / DR290MC）四张表
-- 对应实体：src/Infrastructure/Data/Persistence/Mmt*.cs
-- 对应映射：src/Infrastructure/Data/Persistence/dbContext.cs  OnModelCreating
-- 数据库：NX-lims（dbContext 连接串）；脚本可重复执行
--
-- 两处有意偏离（勿擅自改回）：
--   1) 曲线点表的数值列一律 float(53)（= .NET double）而非 decimal。
--      原软件 SQLite 里存的是 IEEE binary64，只有同表示才能逐位复现旧指标。
--   2) 曲线点表用复合主键聚簇，不用 identity / Guid 主键。
--      166 万行，按 (test_id, specimen_no, surface) 的读/删都是范围操作，
--      多余的主键与二级索引只会拖慢导入。
--
-- 不落库的内容：最大值/最小值/平均值/CV 统计行、1–5 级评级 —— 全部读时现算。
-- ============================================================
-- 筛选索引 UX_mmt_test_source_legacy 要求 QUOTED_IDENTIFIER ON；
-- sqlcmd 默认 OFF，故在脚本里显式打开（否则 CREATE INDEX 会报 1934）。
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
SET ANSI_PADDING ON;
GO

-- ------------------------------------------------------------
-- 1. mmt_test —— 一次测试一行（记录头）
-- ------------------------------------------------------------
IF OBJECT_ID(N'dbo.mmt_test', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.mmt_test
    (
        id                  uniqueidentifier NOT NULL CONSTRAINT PK_mmt_test PRIMARY KEY, -- Id, 主键, ValueGeneratedNever
        record_name         nvarchar(100)    NOT NULL, -- RecordName 记录名（沿用原软件名，如 样501043）
        test_date           datetime2        NOT NULL, -- TestDate 测试日期
        standard_no         nvarchar(50)     NULL,     -- StandardNo 标准号（如 GB/T 21655.2）
        material            nvarchar(100)    NULL,     -- Material 材质（原 SYL）
        sample_no           nvarchar(100)    NULL,     -- SampleNo 样品号（原 Sname）
        sample_name         nvarchar(200)    NULL,     -- SampleName 样品名称
        specimen_radius_mm  decimal(9,2)     NULL,     -- SpecimenRadiusMm 试样半径(mm)
        equipment_model     nvarchar(50)     NULL,     -- EquipmentModel 设备型号（原 InstS）
        temperature         float(53)        NULL,     -- Temperature 环境温度(℃)
        humidity            float(53)        NULL,     -- Humidity 环境湿度(%RH)
        operator            nvarchar(50)     NULL,     -- Operator 操作员
        specimen_count      int              NOT NULL CONSTRAINT DF_mmt_test_specimen_count DEFAULT (0),
                                                       -- SpecimenCount 每组试样数（原 Ttimes，仅记录头保留；统计行按全部试样算）
        top_coefficient     float(53)        NOT NULL, -- TopCoefficient 本次测试的浸水面修正系数快照
        bottom_coefficient  float(53)        NOT NULL, -- BottomCoefficient 本次测试的渗水面修正系数快照
        metrics_source      nvarchar(20)     NOT NULL CONSTRAINT DF_mmt_test_metrics_source DEFAULT (N'computed'),
                                                       -- MetricsSource computed / legacy_tabulated（无曲线记录只存原指标）
        source_system       nvarchar(20)     NOT NULL CONSTRAINT DF_mmt_test_source_system DEFAULT (N'new'),
                                                       -- SourceSystem new / legacy
        legacy_sid          int              NULL,     -- LegacySid 原 SQLite File_index.Sid
        created_at          datetime2        NOT NULL CONSTRAINT DF_mmt_test_created_at DEFAULT (SYSUTCDATETIME()),
        created_by          nvarchar(50)     NULL
    );
END
GO


-- 老库已建过列的直接删（幂等）；新库建表就带不上这一列。
IF COL_LENGTH(N'dbo.mmt_test', N'condition') IS NOT NULL
BEGIN
    -- 列上有默认约束 DF_mmt_test_condition，必须先解掉才能 DROP COLUMN。
    -- EXEC(...) 只吃变量不接受表达式，拼好的语句先落到 @conditionSql。
    DECLARE @conditionSql nvarchar(400);
    SELECT @conditionSql = N'ALTER TABLE dbo.mmt_test DROP CONSTRAINT ' + QUOTENAME(dc.name)
    FROM sys.default_constraints dc
    JOIN sys.columns c
      ON c.object_id = dc.parent_object_id
     AND c.column_id = dc.parent_column_id
    WHERE dc.parent_object_id = OBJECT_ID(N'dbo.mmt_test')
      AND c.name = N'condition';

    IF @conditionSql IS NOT NULL
        EXEC sp_executesql @conditionSql;

    ALTER TABLE dbo.mmt_test DROP COLUMN condition;
END
GO

-- 导入幂等键：同一 legacy_sid 只允许一条；新记录 legacy_sid 为 NULL，不参与唯一约束
IF NOT EXISTS (SELECT 1 FROM sys.indexes
               WHERE name = N'UX_mmt_test_source_legacy' AND object_id = OBJECT_ID(N'dbo.mmt_test'))
BEGIN
    CREATE UNIQUE INDEX UX_mmt_test_source_legacy
        ON dbo.mmt_test (source_system, legacy_sid)
        WHERE legacy_sid IS NOT NULL;
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes
               WHERE name = N'IX_mmt_test_test_date' AND object_id = OBJECT_ID(N'dbo.mmt_test'))
BEGIN
    CREATE INDEX IX_mmt_test_test_date ON dbo.mmt_test (test_date DESC);
END
GO

-- ------------------------------------------------------------
-- 2. mmt_specimen —— 一次测试的每个试样一行（10 项指标）
-- ------------------------------------------------------------
IF OBJECT_ID(N'dbo.mmt_specimen', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.mmt_specimen
    (
        id           uniqueidentifier NOT NULL CONSTRAINT PK_mmt_specimen PRIMARY KEY, -- Id, 主键, ValueGeneratedNever
        test_id      uniqueidentifier NOT NULL, -- TestId
        specimen_no  int              NOT NULL, -- SpecimenNo 试样号（原结果表序号，从 1 开始）
        wt_top       float(53)        NOT NULL, -- WtTop 浸水面浸湿时间(s)
        wt_bottom    float(53)        NOT NULL, -- WtBottom 渗水面浸湿时间(s)
        ar_top       float(53)        NOT NULL, -- ArTop 浸水面吸水速率(%/s)
        ar_bottom    float(53)        NOT NULL, -- ArBottom 渗水面吸水速率(%/s)
        mwr_top      float(53)        NOT NULL, -- MwrTop 浸水面最大浸湿半径(mm)
        mwr_bottom   float(53)        NOT NULL, -- MwrBottom 渗水面最大浸湿半径(mm)
        ss_top       float(53)        NOT NULL, -- SsTop 浸水面扩散速率(mm/s)
        ss_bottom    float(53)        NOT NULL, -- SsBottom 渗水面扩散速度(mm/s)
        aopi         float(53)        NOT NULL, -- Aopi 累积单向传递指数
        ommc         float(53)        NOT NULL, -- Ommc 液态水分管理综合指数
        created_at   datetime2        NOT NULL CONSTRAINT DF_mmt_specimen_created_at DEFAULT (SYSUTCDATETIME()),
        CONSTRAINT FK_mmt_specimen_mmt_test FOREIGN KEY (test_id)
            REFERENCES dbo.mmt_test (id) ON DELETE NO ACTION
    );
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes
               WHERE name = N'UX_mmt_specimen_test_specimen' AND object_id = OBJECT_ID(N'dbo.mmt_specimen'))
BEGIN
    CREATE UNIQUE INDEX UX_mmt_specimen_test_specimen
        ON dbo.mmt_specimen (test_id, specimen_no);
END
GO

-- 两列无默认约束、无索引，直接删即可（幂等）；新库建表就带不上这两列。
IF COL_LENGTH(N'dbo.mmt_specimen', N'group_index') IS NOT NULL
    ALTER TABLE dbo.mmt_specimen DROP COLUMN group_index;
GO

IF COL_LENGTH(N'dbo.mmt_specimen', N'seq_in_group') IS NOT NULL
    ALTER TABLE dbo.mmt_specimen DROP COLUMN seq_in_group;
GO

-- ------------------------------------------------------------
-- 3. mmt_curve_point —— 原始曲线点（166 万行）
--    一个采样点 × 一个表面 × 一个试样一行
-- ------------------------------------------------------------
IF OBJECT_ID(N'dbo.mmt_curve_point', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.mmt_curve_point
    (
        test_id     uniqueidentifier NOT NULL, -- TestId
        specimen_no int              NOT NULL, -- SpecimenNo 试样号（1 基）
        surface     tinyint          NOT NULL, -- Surface 0=浸水面(上) / 1=渗水面(下)
        point_index int              NOT NULL, -- PointIndex 该表面内的采样序（0 基）
        time_sec    float(53)        NOT NULL, -- TimeSec 时间(s)（原 TimeV）
        r1          float(53)        NOT NULL, -- R1 传感器1 含水量
        r2          float(53)        NOT NULL, -- R2
        r3          float(53)        NOT NULL, -- R3
        r4          float(53)        NOT NULL, -- R4
        r5          float(53)        NOT NULL, -- R5
        r6          float(53)        NOT NULL, -- R6
        radius      float(53)        NOT NULL, -- Radius 当前浸湿半径档位（原 Radius）
        CONSTRAINT PK_mmt_curve_point PRIMARY KEY CLUSTERED
            (test_id, specimen_no, surface, point_index),
        CONSTRAINT FK_mmt_curve_point_mmt_test FOREIGN KEY (test_id)
            REFERENCES dbo.mmt_test (id) ON DELETE NO ACTION
    );
END
GO

-- ------------------------------------------------------------
-- 4. mmt_calibration_config —— 修正系数配置（只一行）
-- ------------------------------------------------------------
IF OBJECT_ID(N'dbo.mmt_calibration_config', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.mmt_calibration_config
    (
        id                 uniqueidentifier NOT NULL CONSTRAINT PK_mmt_calibration_config PRIMARY KEY,
        top_coefficient    float(53)        NOT NULL, -- TopCoefficient 浸水面修正系数
        bottom_coefficient float(53)        NOT NULL, -- BottomCoefficient 渗水面修正系数
        updated_at         datetime2        NOT NULL, -- UpdatedAt
        updated_by         nvarchar(50)     NULL      -- UpdatedBy
    );
END
GO

-- 种子：原软件默认 0.65 / 0.75（幂等，已有数据则跳过）
IF NOT EXISTS (SELECT 1 FROM dbo.mmt_calibration_config)
BEGIN
    INSERT INTO dbo.mmt_calibration_config (id, top_coefficient, bottom_coefficient, updated_at, updated_by)
    VALUES (NEWID(), 0.65, 0.75, SYSUTCDATETIME(), N'system');
END
GO
