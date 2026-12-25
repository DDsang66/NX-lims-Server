# 独立数据库设计 (schema: param_engine)

SQL 脚本：`database/schema-v1.sql`。
旧数据映射：`database/legacy-mapping.md`。
EF 映射模板：`src/ParamEngine.Infrastructure/Persistence/ParamEngineDbContext.cs`。

## 1. 所有权边界

- 模块拥有独立 schema `param_engine`，与 NX-lims 数据库可以同实例但**不共享 DbContext**，不做跨 schema/跨库外键；
- 外部标识（`testItemId`、`standardIds`、`buyerCode`、`scopeId`）一律作为不透明字符串/值，由宿主的 Adapter 解析和回写；
- 运行路径优先读取 **已发布快照** `rule_set_versions`，避免线上计算被草稿编辑影响；
- 定义表（`param_rules`、`formulas`、`param_structures`）用于编辑与发布，不直接参与运行时。

## 2. 表说明

| 表 | 用途 |
|---|---|
| `rule_set_versions` | 不可变发布快照：`version`、`schema_version`、`payload_json`、`is_active`、`published_at_utc`。运行时按版本或 active 版本读取 |
| `param_structures` | 参数结构定义与 JSON Schema |
| `formulas` | 公式定义、条件字段、模板表达式 |
| `standard_families` | 标准族定义（模块侧副本/映射；若 ODM 完全由外部提供可改为可选） |
| `param_rules` | 规则的表达式树（`condition_tree_json`）、命中动作（`actions_json`）、优先级、激活状态；动作与条件分层 |
| `formula_standard_families` | 模块内部关联 |
| `structure_standard_families` | 模块内部关联 |
| `condition_pools`（可选） | 仅当模块需要保存条件池时使用；`scope_type/scope_id` 替代 `check_list_id` |
| `rule_set_audit_logs`（可选） | 发布、激活、回滚审计 |

## 3. 发布流程（建议）

1. 编辑定义表（draft）；
2. 校验表达式树与字段/类型；
3. 打包规则集快照，写入 `rule_set_versions`（新 version，`payload_json` + `schema_version`）；
4. 将旧 active 置 false，新 version 置 true（事务内更新）；
5. 运行时按 `ruleSetVersion` 固定版本或读取 active 版本；
6. 回滚 = 把目标历史 version 重新置 active，不修改历史 payload。

## 4. EF Core 约定

- `ParamEngineDbContext` 使用 `HasDefaultSchema("param_engine")`；
- 运行时最小映射只需要 `rule_set_versions`；后续可按需增加定义表实体；
- 数据库更新仍按项目约定通过 SQL 脚本 + 反向工程同步，不要只靠手工修改映射字段；
- 迁移脚本必须幂等（`IF OBJECT_ID(...) IS NULL`），便于测试库重复执行。

## 5. v1 待确认项

1. 规则集是全局单版本还是按 `testItemId/standardFamily/buyer` 分别发布？若需要矩阵，可为 `rule_set_versions` 增加 `scope_key`，但 runtime request 仍需明确解析规则；
2. `condition_pools` 是否真的由模块持久化；若宿主已有条件池，模块只保留 `ParamEvaluationRequest.Conditions`；
3. `standard_families` 是否需要独立维护，或只保存 `standardFamilyCode` 的索引。
