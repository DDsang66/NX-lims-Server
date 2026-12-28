-- ODM-NX Host 数据库变更脚本：移除 Standard/StandardFamily/ProcedureProfile 的 role 字段，
-- 并为 Standard 增加人工标准代码 standard_code（系统 StandardId 与标准代码分离）。
--
-- 执行顺序：先清空 Host 业务数据，再变更表结构。
-- 注意：本脚本会清空 odm_nx_host schema 下的所有业务数据（演示/开发环境用），请先确认并备份！
-- 对应 EF 迁移：UpdateScopeRoleAndStandardCode（20261226172507_UpdateScopeRoleAndStandardCode）

IF NOT EXISTS (SELECT 1 FROM sys.schemas WHERE name = N'odm_nx_host')
BEGIN
    EXEC(N'CREATE SCHEMA [odm_nx_host]');
END
GO

-- ===== 1. 清空数据（先子表/无外键表，后主表） =====
DELETE FROM [odm_nx_host].[evaluation_runs];
DELETE FROM [odm_nx_host].[rule_set_authoring_documents];
DELETE FROM [odm_nx_host].[rule_set_publications];
DELETE FROM [odm_nx_host].[applicability_policies];
DELETE FROM [odm_nx_host].[requirement_policies];
DELETE FROM [odm_nx_host].[test_item_standard_binding_requirements];
DELETE FROM [odm_nx_host].[test_item_standard_bindings];
DELETE FROM [odm_nx_host].[buyer_manual_policies];
DELETE FROM [odm_nx_host].[buyer_package_lines];
DELETE FROM [odm_nx_host].[buyer_packages];
DELETE FROM [odm_nx_host].[buyers];
DELETE FROM [odm_nx_host].[procedure_profile_parameter_contributions];
DELETE FROM [odm_nx_host].[procedure_profiles];
DELETE FROM [odm_nx_host].[standard_parameter_contributions];
DELETE FROM [odm_nx_host].[standard_family_parameter_contributions];
DELETE FROM [odm_nx_host].[standards];
DELETE FROM [odm_nx_host].[standard_families];
DELETE FROM [odm_nx_host].[test_item_parameter_requirements];
DELETE FROM [odm_nx_host].[test_item_requirement_groups];
DELETE FROM [odm_nx_host].[test_items];
DELETE FROM [odm_nx_host].[param_definitions];
GO

-- ===== 2. 变更表结构 =====

-- 2.1 移除 role 列
IF COL_LENGTH(N'odm_nx_host.standards', N'role') IS NOT NULL
    ALTER TABLE [odm_nx_host].[standards] DROP COLUMN [role];

IF COL_LENGTH(N'odm_nx_host.standard_families', N'role') IS NOT NULL
    ALTER TABLE [odm_nx_host].[standard_families] DROP COLUMN [role];

IF COL_LENGTH(N'odm_nx_host.procedure_profiles', N'role') IS NOT NULL
    ALTER TABLE [odm_nx_host].[procedure_profiles] DROP COLUMN [role];
GO

-- 2.2 standards 增加 standard_code（数据已清空，可直接建 NOT NULL 列）
IF COL_LENGTH(N'odm_nx_host.standards', N'standard_code') IS NULL
BEGIN
    ALTER TABLE [odm_nx_host].[standards]
        ADD [standard_code] nvarchar(128) NOT NULL
            CONSTRAINT [DF_standards_standard_code] DEFAULT (N'');
    ALTER TABLE [odm_nx_host].[standards]
        DROP CONSTRAINT [DF_standards_standard_code];
END
GO

IF NOT EXISTS (
    SELECT 1 FROM sys.indexes
    WHERE name = N'UX_standards_standard_code'
      AND object_id = OBJECT_ID(N'[odm_nx_host].[standards]'))
BEGIN
    CREATE UNIQUE INDEX [UX_standards_standard_code]
        ON [odm_nx_host].[standards] ([standard_code]);
END
GO

-- 可选：若使用 EF 迁移管理表，补充记录本次迁移，避免后续 dotnet ef database update 重复执行。
IF OBJECT_ID(N'[odm_nx_host].[__EFMigrationsHistory]', N'U') IS NOT NULL
   AND NOT EXISTS (
       SELECT 1 FROM [odm_nx_host].[__EFMigrationsHistory]
       WHERE [MigrationId] = N'20261226172507_UpdateScopeRoleAndStandardCode')
BEGIN
    INSERT INTO [odm_nx_host].[__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261226172507_UpdateScopeRoleAndStandardCode', N'9.0.7');
END
GO
