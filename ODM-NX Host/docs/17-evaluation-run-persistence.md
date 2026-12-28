# 17 中性运行记录持久化与回放（P8-06）

> 状态：**已实现（2026-12-25）**。Host 拥有中性 `evaluation_runs` 表与 `IEvaluationRunStore` 端口；外部业务单据只保存 `RunId`/`ExternalReference`，不引入 CheckListItem 等宿主业务类型。

## 1. 保存模型

`evaluation_runs`（迁移 `AddEvaluationRunStore`）：

| 列 | 说明 |
|---|---|
| `run_id` | 运行标识主键 |
| `test_item_id` / `buyer_id` | 查询过滤 |
| `standard_ids_json` | 标准集合 JSON |
| `outcome` / `validation_status` / `requires_manual_review` | 摘要与人工裁定筛选 |
| `external_reference` | 不透明外部关联号 |
| `record_version` | 内部记录 JSON 版本（当前 `1.0`） |
| `request_json` | 规范化 `EvaluationRequest` 快照 |
| `result_json` | 完整 `EvaluationRunResult`（含 Plan/Parameters/Resolutions/LayerExecutions/Validation/Diagnostics） |
| `trace_truncated` | 是否裁剪 RuleTraces |
| `evaluated_at_utc` / `stored_at_utc` | 求值与落库时间 |

- 只保存成功/NA 的 `EvaluationRunResult`；`Result.Fail` 不写入该表；
- `EvaluationRunJson` 使用 Web camelCase + 枚举字符串，并把 `object` 值在往返时归一化为普通 CLR 值；
- 默认最大结果 JSON 为 2MB（`EvaluationRunPersistenceOptions.MaxResultJsonBytes`）；超过时清空各层 `RuleTraces` 但保留层摘要/Plan/Parameters/Validation/Resolutions/Diagnostics，并标记 `trace_truncated=true`。

## 2. 应用服务与端口

- `IEvaluationRunStore`：`AddAsync / GetAsync / QueryAsync`，Infrastructure `EvaluationRunStore` EF 实现；
- `IEvaluationRunService`：
  - `EvaluateAndStoreAsync`：调用现有编排器成功后保存记录；
  - `GetRecordAsync` / `GetResultAsync`；
  - `QueryAsync`：按 TestItem/Buyer/ExternalReference/Outcome/ValidationStatus/RequiresManualReview/时间过滤，返回摘要与总数，按 `EvaluatedAtUtc desc, RunId desc` 排序；
  - `ReplayAsync`：按保存的计划做确定性回放并对比差异；
  - `ReevaluateWithCurrentConfigAsync`：用保存请求按当前配置重新评估，与确定性回放分离。
- `IEvaluationReplayRuntime`：回放专用 Core 执行端口；Infrastructure `ReplayEvaluationRuntime` 使用 `ReplayScopedRuleSetProvider`，按精确 Reference 允许 `Published/Active/Archived`；
  - 正常求值 `ScopedRuleSetProvider` 仍只允许 `Published/Active`，两套语义隔离。

## 3. 确定性回放

`EvaluationOrchestrator.ReplayAsync(request, storedResult)`：

1. 使用保存的 `EvaluationRunResult.Plan`（含控制层、依赖、来源优先级、Sealed/Hidden、需求、能力提供者决策）；
2. 使用保存的 `PackageSelections` / `ApplicabilityDecisions` 重建上下文，不重新执行套餐/适用性/计划解析；
3. 按保存的层顺序执行，重新生成 `Parameters`、`ParameterResolutions`、`LayerExecutions`、`Validation` 与 `SourceConflicts`；
4. `EvaluationRunComparer` 对比：
   - Outcome
   - Parameters
   - Validation（RequirementItems / ParameterValidations / SourceConflicts）
   - 最终选中的 ParameterResolutions
   - LayerExecutions 摘要与 RuleTraces（`trace_truncated=true` 时跳过 RuleTraces）
5. 返回差异列表；`IsMatch` 为差异列表为空。

配置变更后回放仍读取保存的计划与归档的规则集版本，不静默切换当前 Active 配置。

## 4. DI 注册

- Application：`IEvaluationRunService → EvaluationRunService`（Scoped）、`EvaluationRunPersistenceOptions`（Singleton）；
- Infrastructure：`IEvaluationRunStore → EvaluationRunStore`、`IEvaluationReplayRuntime → ReplayEvaluationRuntime`。

## 5. 测试

`EvaluationRunPersistenceTests` 覆盖：

- 求值并保存、按 RunId 读取记录/结果、摘要查询过滤与总数；
- 归档 v1、启用 v2 并更新当前配置后：确定性回放仍得到 v1 且匹配原始结果；当前配置重评估得到 v2；原始记录不被覆盖；
- Trace 超阈值裁剪：保留核心结果、标记 `trace_truncated`、回放仍匹配；
- 失败求值不写入记录。

## 6. 接口返回约定

- `EvaluateAndStoreAsync` 仍返回 `Result<EvaluationRunResult>`，调用方通过 `result.RunId` 读取/回放；
- 记录查询返回 `EvaluationRunRecord` / `EvaluationRunQueryResult` 中性契约，不暴露 EF 实体。
