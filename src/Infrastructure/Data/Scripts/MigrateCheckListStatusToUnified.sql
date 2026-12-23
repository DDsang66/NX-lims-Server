/* ============================================================================
   脚本名称：MigrateCheckListStatusToUnified.sql
   目标库  ：SQL Server —— src 新架构自有库（NX-lims Lab Command Sys）
   目标表  ：dbo.check_list、dbo.check_list_item
   执行时机：仅开发环境，在发布新 CheckListStatus 枚举代码【之前】执行一次
   幂等说明：一次性迁移脚本，不要重复执行（旧值 1 与新值 1 含义不同）。

   背景：
       原 CheckListStatus（CheckList / CheckListItem）与 DataSheetStatus 生命周期
       状态不一致且数值冲突：
         旧 CheckListStatus: Created=0, Validated=1, InProgress=2, Completed=3, Rejected=4
         新 CheckListStatus（对齐 DataSheetStatus 生命周期）:
             Created=1, InProgress=2, Rejected=3, Completed=4, Released=5, Approved=9

   迁移映射：
       0 Created    -> 1 Created
       1 Validated  -> 9 Approved
       2 InProgress -> 2 InProgress
       3 Completed  -> 4 Completed
       4 Rejected   -> 3 Rejected

   注意：
       - 请在执行前备份/确认数据库可重置（开发环境）；
       - 执行完成后再发布后端枚举变更代码。
   ============================================================================ */

UPDATE dbo.check_list
SET status = CASE status
    WHEN 0 THEN 1  -- Created
    WHEN 1 THEN 9  -- Validated -> Approved
    WHEN 2 THEN 2  -- InProgress
    WHEN 3 THEN 4  -- Completed
    WHEN 4 THEN 3  -- Rejected
    ELSE status
END;
GO

UPDATE dbo.check_list_item
SET status = CASE status
    WHEN 0 THEN 1  -- Created
    WHEN 1 THEN 9  -- Validated -> Approved
    WHEN 2 THEN 2  -- InProgress
    WHEN 3 THEN 4  -- Completed
    WHEN 4 THEN 3  -- Rejected
    ELSE status
END;
GO
