-- ============================================================
-- Standard PDF 条款号与条款实际案例表
-- 对应实体：src/Infrastructure/Data/Persistence/StandardPdfClause.cs
--           src/Infrastructure/Data/Persistence/StandardPdfClauseCase.cs
-- 数据库：NX-lims（dbContext 连接串）；脚本可重复执行
-- ============================================================
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
SET ANSI_PADDING ON;
GO

IF OBJECT_ID(N'dbo.standard_pdf_clause', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.standard_pdf_clause
    (
        id           uniqueidentifier NOT NULL CONSTRAINT PK_standard_pdf_clause PRIMARY KEY,
        version_id   uniqueidentifier NOT NULL,
        clause_no    nvarchar(50)     NOT NULL,
        title        nvarchar(300)    NULL,
        page_no      int              NOT NULL,
        level        int              NOT NULL,
        sort_order   int              NOT NULL,
        created_at   datetime2        NOT NULL CONSTRAINT DF_standard_pdf_clause_created_at DEFAULT (SYSUTCDATETIME())
    );
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes
               WHERE name = N'UX_standard_pdf_clause_version_no'
                 AND object_id = OBJECT_ID(N'dbo.standard_pdf_clause'))
BEGIN
    CREATE UNIQUE INDEX UX_standard_pdf_clause_version_no
        ON dbo.standard_pdf_clause (version_id, clause_no);
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes
               WHERE name = N'IX_standard_pdf_clause_version_id'
                 AND object_id = OBJECT_ID(N'dbo.standard_pdf_clause'))
BEGIN
    CREATE INDEX IX_standard_pdf_clause_version_id
        ON dbo.standard_pdf_clause (version_id);
END
GO

IF OBJECT_ID(N'dbo.standard_pdf_clause_case', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.standard_pdf_clause_case
    (
        id             uniqueidentifier NOT NULL CONSTRAINT PK_standard_pdf_clause_case PRIMARY KEY,
        clause_id      uniqueidentifier NOT NULL,
        case_title     nvarchar(200)    NULL,
        case_reference nvarchar(100)    NULL,
        case_url       nvarchar(500)    NULL,
        summary        nvarchar(1000)   NULL,
        sort_order     int              NOT NULL CONSTRAINT DF_standard_pdf_clause_case_sort DEFAULT (0),
        created_at     datetime2        NOT NULL CONSTRAINT DF_standard_pdf_clause_case_created_at DEFAULT (SYSUTCDATETIME())
    );
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes
               WHERE name = N'IX_standard_pdf_clause_case_clause_id'
                 AND object_id = OBJECT_ID(N'dbo.standard_pdf_clause_case'))
BEGIN
    CREATE INDEX IX_standard_pdf_clause_case_clause_id
        ON dbo.standard_pdf_clause_case (clause_id);
END
GO
