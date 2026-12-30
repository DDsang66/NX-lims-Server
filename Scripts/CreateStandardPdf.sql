-- ============================================================
-- Standard PDF 版本表（一个标准可上传多个 PDF 版本）
-- 对应实体：src/Infrastructure/Data/Persistence/StandardPdfVersion.cs
-- 对应映射：src/Infrastructure/Data/Persistence/dbContext.cs  OnModelCreating
-- 数据库：NX-lims（dbContext 连接串）；脚本可重复执行
-- ============================================================
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
SET ANSI_PADDING ON;
GO

IF OBJECT_ID(N'dbo.standard_pdf_version', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.standard_pdf_version
    (
        id              uniqueidentifier NOT NULL CONSTRAINT PK_standard_pdf_version PRIMARY KEY,
        standard_code   nvarchar(100)    NOT NULL,
        remark          nvarchar(500)    NULL,
        version_no      nvarchar(50)     NOT NULL,
        file_name       nvarchar(260)    NOT NULL,
        storage_path    nvarchar(500)    NOT NULL,
        file_size       bigint           NOT NULL CONSTRAINT DF_standard_pdf_file_size DEFAULT (0),
        clause_numbers  nvarchar(max)    NULL,
        uploaded_by     nvarchar(100)    NULL,
        uploaded_at     datetime2        NOT NULL CONSTRAINT DF_standard_pdf_uploaded_at DEFAULT (SYSUTCDATETIME()),
        edited_by       nvarchar(100)    NULL,
        edited_at       datetime2        NULL,
        created_at      datetime2        NOT NULL CONSTRAINT DF_standard_pdf_created_at DEFAULT (SYSUTCDATETIME()),
        updated_at      datetime2        NULL
    );
END
GO

-- 已有旧表时补备注列（旧版 standard_name 已停用，保留列不动）
IF COL_LENGTH(N'dbo.standard_pdf_version', N'remark') IS NULL
BEGIN
    ALTER TABLE dbo.standard_pdf_version ADD remark nvarchar(500) NULL;
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes
               WHERE name = N'UX_standard_pdf_version_standard_version'
                 AND object_id = OBJECT_ID(N'dbo.standard_pdf_version'))
BEGIN
    CREATE UNIQUE INDEX UX_standard_pdf_version_standard_version
        ON dbo.standard_pdf_version (standard_code, version_no);
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes
               WHERE name = N'IX_standard_pdf_version_standard_code'
                 AND object_id = OBJECT_ID(N'dbo.standard_pdf_version'))
BEGIN
    CREATE INDEX IX_standard_pdf_version_standard_code
        ON dbo.standard_pdf_version (standard_code);
END
GO
