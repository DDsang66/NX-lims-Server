/* ============================================================================
   脚本名称：AddTemplateCalculationMode.sql
   目标库  ：SQL Server —— src 新架构自有库（NX-lims Lab Command Sys）
   目标表  ：dbo.templates
   执行时机：在把数据库模型反向工程到后端【之前】执行一次
   幂等说明：列已存在则跳过；UPDATE 仅填充 calculation_mode IS NULL 的模板

   功能说明：
       为模板增加 calculation_mode 字段，用于绑定 DataSheet 自动计算方案。
       例：calculation_mode = 'DIM_001' 表示该模板的数据单走 DIM_001 计算策略。
       为 NULL 时后端会回退按 DataSheet.TestItemId 匹配。

   反向工程提示：
       执行完成后，用 EF Core Scaffold（或 VS「反向工程」向导）刷新
       dbo.templates 对应实体，生成/补充 Persistence.Template.CalculationMode 与
       DbContext 映射；不要在代码中手写该列的 EF 映射。
       （在反向工程完成前，Repository 通过反射兼容读取该属性。）

   回滚：
       -- ALTER TABLE dbo.templates DROP COLUMN calculation_mode;
   ============================================================================ */

IF COL_LENGTH(N'dbo.templates', N'calculation_mode') IS NULL
BEGIN
    ALTER TABLE dbo.templates ADD calculation_mode NVARCHAR(64) NULL;
END
GO

-- 将已有的 DIM_001 模板绑定到 DIM_001 计算方案
-- 判定依据：template_index JSON 中的 TestItemId 为 DIM_001
UPDATE dbo.templates
SET calculation_mode = N'DIM_001'
WHERE calculation_mode IS NULL
  AND (
        JSON_VALUE(template_index, '$.TestItemId') = N'DIM_001'
        OR JSON_VALUE(template_index, '$.testItemId') = N'DIM_001'
      );
GO
